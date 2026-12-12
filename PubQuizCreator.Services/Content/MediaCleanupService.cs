using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using PubQuizCreator.Data;

namespace PubQuizCreator.Services.Content;

public class MediaCleanupService(IDbContextFactory<AppDbContext> dbFactory, MediaService mediaService,
    ILogger<MediaCleanupService> logger)
{
    #region Public Methods

    // Call after the database change: a question and its source idea share the same file
    public async Task DeleteOrphanedAsync(string? fileName, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return;
        }

        await using var db = await dbFactory.CreateDbContextAsync(ct);

        var isReferenced = await db.Questions.AnyAsync(q => q.MediaFile == fileName, ct)
            || await db.Ideas.AnyAsync(i => i.MediaFile == fileName && !i.IsProcessed, ct);

        if (isReferenced)
        {
            return;
        }

        try
        {
            mediaService.Delete(fileName);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The database is already consistent, a leftover file must not fail the operation
            logger.LogWarning(ex, "Could not delete media file '{FileName}'.", fileName);
        }
    }

    #endregion Public Methods
}
