using Microsoft.Extensions.Configuration;
using PubQuizCreator.Core;
using PubQuizCreator.Services.Content;
using Xunit;

namespace PubQuizCreator.Tests;

public class SettingsServiceTests
{
    #region Public Methods

    [Fact]
    public void GetFormatTitle_Configured_ReturnsConfiguredFormat()
    {
        var service = new SettingsService(CreateConfiguration(("Export:TitleFormat", "Q{position}")));

        var result = service.GetFormatTitle();

        Assert.Equal("Q{position}", result);
    }

    [Fact]
    public void GetFormatTitle_NotConfigured_ReturnsDefaultFormat()
    {
        var service = new SettingsService(CreateConfiguration());

        var result = service.GetFormatTitle();

        Assert.Equal("Question {position}", result);
    }

    [Fact]
    public void GetPathOverride_AbsolutePath_ReturnsUnchanged()
    {
        var absolute = Path.Combine(Path.GetTempPath(), "custom.json");
        var configuration = CreateConfiguration(("App:SettingsOverridePath", absolute));

        var result = SettingsService.GetPathOverride(configuration);

        Assert.Equal(absolute, result);
    }

    [Fact]
    public void GetPathOverride_NotConfigured_ReturnsFileInBaseDirectory()
    {
        var configuration = CreateConfiguration();

        var result = SettingsService.GetPathOverride(configuration);

        Assert.Equal(Path.Combine(AppContext.BaseDirectory, "settings.override.json"), result);
    }

    [Fact]
    public void GetPathOverride_RelativePath_CombinesWithBaseDirectory()
    {
        var configuration = CreateConfiguration(("App:SettingsOverridePath", "config/custom.json"));

        var result = SettingsService.GetPathOverride(configuration);

        Assert.Equal(Path.Combine(AppContext.BaseDirectory, "config/custom.json"), result);
    }

    [Fact]
    public void GetPlaceholders_BlankEntry_FallsBackToDefault()
    {
        var service = new SettingsService(CreateConfiguration(("Export:Placeholders:ShapeTitle", "   ")));

        var result = service.GetPlaceholders();

        Assert.Equal(Constants.TemplateShapeTitle, result.ShapeTitle);
    }

    [Fact]
    public void GetPlaceholders_Configured_ReturnsConfiguredNames()
    {
        var service = new SettingsService(CreateConfiguration(
            ("Export:Placeholders:ShapeQuestion", "Frage"),
            ("Export:Placeholders:SlideAnswer", "Antwort")));

        var result = service.GetPlaceholders();

        Assert.Equal("Frage", result.ShapeQuestion);
        Assert.Equal("Antwort", result.SlideAnswer);
        Assert.Equal(Constants.TemplateSlideQuestion, result.SlideQuestion);
    }

    [Fact]
    public void GetPlaceholders_NotConfigured_ReturnsDefaults()
    {
        var service = new SettingsService(CreateConfiguration());

        var result = service.GetPlaceholders();

        Assert.Equal(Constants.TemplateShapeAnswer, result.ShapeAnswer);
        Assert.Equal(Constants.TemplateShapeAnswerDescription, result.ShapeAnswerDescription);
        Assert.Equal(Constants.TemplateShapeAudio, result.ShapeAudio);
        Assert.Equal(Constants.TemplateShapeImage, result.ShapeImage);
        Assert.Equal(Constants.TemplateShapeQuestion, result.ShapeQuestion);
        Assert.Equal(Constants.TemplateShapeQuestionDescription, result.ShapeQuestionDescription);
        Assert.Equal(Constants.TemplateShapeTitle, result.ShapeTitle);
        Assert.Equal(Constants.TemplateShapeVideo, result.ShapeVideo);
        Assert.Equal(Constants.TemplateSlideAnswer, result.SlideAnswer);
        Assert.Equal(Constants.TemplateSlideAudio, result.SlideAudio);
        Assert.Equal(Constants.TemplateSlideImage, result.SlideImage);
        Assert.Equal(Constants.TemplateSlideQuestion, result.SlideQuestion);
        Assert.Equal(Constants.TemplateSlideVideo, result.SlideVideo);
    }

    [Fact]
    public void GetPptxTemplateNames_BlankEntries_AreFiltered()
    {
        var service = new SettingsService(CreateConfiguration(
            ("Export:PptxTemplates:0", "a.pptx"),
            ("Export:PptxTemplates:1", "   "),
            ("Export:PptxTemplates:2", "b.potx")));

        var result = service.GetPptxTemplateNames().ToArray();

        string[] expected = ["a.pptx", "b.potx"];
        Assert.Equal(expected, result);
    }

    [Fact]
    public void GetPptxTemplateNames_NotConfigured_ReturnsEmpty()
    {
        var service = new SettingsService(CreateConfiguration());

        var result = service.GetPptxTemplateNames().ToArray();

        Assert.Empty(result);
    }

    [Fact]
    public void GetPptxTemplatePath_EmptyName_ReturnsNull()
    {
        var service = new SettingsService(CreateConfiguration());

        var result = service.GetPptxTemplatePath("");

        Assert.Null(result);
    }

    [Fact]
    public void GetPptxTemplatePath_ParentFolderName_ReturnsNull()
    {
        var root = Directory.CreateTempSubdirectory("pubquiz-templates-");

        try
        {
            var templates = root.CreateSubdirectory("templates");
            File.WriteAllBytes(Path.Combine(root.FullName, "secret.pptx"), [1]);
            var service = new SettingsService(CreateConfiguration(("Export:TemplatesPath", templates.FullName)));

            var result = service.GetPptxTemplatePath("../secret.pptx");

            Assert.Null(result);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public void Read_FontSizeConfigured_ReturnsConfiguredValue()
    {
        var service = new SettingsService(CreateConfiguration(("Print:FontSizeDefault", "9.5")));

        var result = service.Read();

        Assert.Equal(9.5f, result.PrintFontSizeDefault);
    }

    [Fact]
    public void Read_NotConfigured_ReturnsDefaults()
    {
        var service = new SettingsService(CreateConfiguration());

        var result = service.Read();

        Assert.Equal(8f, result.PrintFontSizeDefault);
        Assert.Equal(11f, result.PrintFontSizeHeader);
        Assert.Equal(100, result.TextShortWarnLength);
        Assert.Equal(Constants.TemplateSlideQuestion, result.Placeholders.SlideQuestion);
        Assert.Equal("Question {position}", result.TitleFormat);
        Assert.Empty(result.PptxTemplates);
    }

    [Fact]
    public async Task SaveFileAsync_UnsupportedExtension_ThrowsInvalidOperationException()
    {
        var service = new SettingsService(CreateConfiguration());
        using var stream = new MemoryStream([1]);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.SaveFileAsync(
            content: stream,
            fileName: "template.exe",
            ct: TestContext.Current.CancellationToken));
    }

    #endregion Public Methods

    #region Private Methods

    private static IConfiguration CreateConfiguration(params (string Key, string Value)[] entries)
    {
        var values = entries
            .Select(e => new KeyValuePair<string, string?>(e.Key, e.Value))
            .ToArray();

        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    #endregion Private Methods
}
