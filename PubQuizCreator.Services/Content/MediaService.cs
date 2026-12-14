namespace PubQuizCreator.Services.Content;

public class MediaService(SettingsService settingsService)
{
    #region Private Fields

    // Whitelist, so uploads like .html or .svg can never be served from the app origin
    private static readonly HashSet<string> allowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".aac", ".avif", ".bmp", ".flac", ".gif", ".jpeg", ".jpg", ".m4a", ".mov",
        ".mp3", ".mp4", ".ogg", ".opus", ".png", ".wav", ".webm", ".webp"
    };

    private readonly string storagePath = settingsService.GetPathMedia();

    #endregion Private Fields

    #region Public Methods

    public static string GetUrl(string fileName) => $"/media/{fileName}";

    public static bool IsExtensionAllowed(string fileName)
    {
        return allowedExtensions.Contains(Path.GetExtension(fileName));
    }

    public void Delete(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return;
        }

        var fullPath = Path.Combine(storagePath, Path.GetFileName(fileName));

        if (File.Exists(fullPath))
        {
            File.Delete(fullPath);
        }
    }

    // Mirrors the conditions of the media endpoint, so a link is only offered if it can be served
    public bool IsAvailable(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return false;
        }

        var safeFileName = Path.GetFileName(fileName);

        return IsExtensionAllowed(safeFileName)
            && File.Exists(Path.Combine(storagePath, safeFileName));
    }

    public async Task<byte[]> LoadAsync(string fileName, CancellationToken ct = default)
    {
        var fullPath = Path.Combine(
            storagePath,
            Path.GetFileName(fileName));

        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException("Media file not found.", fullPath);
        }

        var result = await File.ReadAllBytesAsync(
            path: fullPath,
            cancellationToken: ct);

        return result;
    }

    public async Task<string> SaveAsync(Stream stream, string fileName, CancellationToken ct = default)
    {
        var extension = Path.GetExtension(Path.GetFileName(fileName)).ToLowerInvariant();

        if (!allowedExtensions.Contains(extension))
        {
            throw new InvalidOperationException(
                $"Media file type \"{extension}\" is not supported.");
        }

        Directory.CreateDirectory(storagePath);

        var file = $"{Guid.NewGuid():N}{extension}";
        var path = Path.Combine(storagePath, file);

        await using var destination = File.Create(path);

        await stream.CopyToAsync(
            destination: destination,
            cancellationToken: ct);

        return file;
    }

    #endregion Public Methods
}
