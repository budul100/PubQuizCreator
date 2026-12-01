using Microsoft.Extensions.Configuration;
using PubQuizCreator.Services.Content;
using Xunit;

namespace PubQuizCreator.Tests;

public sealed class MediaServiceTests : IDisposable
{
    #region Private Fields

    private readonly MediaService service;
    private readonly DirectoryInfo storage;

    #endregion Private Fields

    #region Public Constructors

    public MediaServiceTests()
    {
        storage = Directory.CreateTempSubdirectory("pubquiz-media-");

        var values = new[] { new KeyValuePair<string, string?>("Media:StoragePath", storage.FullName) };
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();

        service = new MediaService(new SettingsService(configuration));
    }

    #endregion Public Constructors

    #region Public Methods

    [Fact]
    public void Delete_ExistingFile_RemovesFile()
    {
        var path = Path.Combine(storage.FullName, "existing.png");
        File.WriteAllBytes(path, [1]);

        service.Delete("existing.png");

        Assert.False(File.Exists(path));
    }

    [Fact]
    public void Delete_NullFileName_DoesNotThrow()
    {
        var exception = Record.Exception(() => service.Delete(null));

        Assert.Null(exception);
    }

    public void Dispose()
    {
        storage.Delete(recursive: true);
    }

    [Fact]
    public void GetUrl_FileName_ReturnsMediaPath()
    {
        var result = MediaService.GetUrl("abc.png");

        Assert.Equal("/media/abc.png", result);
    }

    [Fact]
    public async Task LoadAsync_MissingFile_ThrowsFileNotFoundException()
    {
        await Assert.ThrowsAsync<FileNotFoundException>(() => service.LoadAsync(
            fileName: "missing.png",
            ct: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task LoadAsync_SavedFile_ReturnsSameBytes()
    {
        byte[] content = [1, 2, 3, 4];
        using var stream = new MemoryStream(content);
        var fileName = await service.SaveAsync(
            stream: stream,
            fileName: "photo.png",
            ct: TestContext.Current.CancellationToken);

        var result = await service.LoadAsync(
            fileName: fileName,
            ct: TestContext.Current.CancellationToken);

        Assert.Equal(content, result);
    }

    [Fact]
    public async Task SaveAsync_UnsupportedExtension_ThrowsInvalidOperationException()
    {
        using var stream = new MemoryStream([1]);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.SaveAsync(
            stream: stream,
            fileName: "page.html",
            ct: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task SaveAsync_UpperCaseExtension_ReturnsGuidNameWithLowerCaseExtension()
    {
        using var stream = new MemoryStream([1]);

        var result = await service.SaveAsync(
            stream: stream,
            fileName: "Photo.PNG",
            ct: TestContext.Current.CancellationToken);

        Assert.EndsWith(".png", result);
        Assert.True(Guid.TryParseExact(Path.GetFileNameWithoutExtension(result), "N", out _));
        Assert.True(File.Exists(Path.Combine(storage.FullName, result)));
    }

    #endregion Public Methods
}
