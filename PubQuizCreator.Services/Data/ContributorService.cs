using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using PubQuizCreator.Core.Models;
using PubQuizCreator.Data;

namespace PubQuizCreator.Services.Data;

public class ContributorService(IDbContextFactory<AppDbContext> dbFactory)
{
    #region Public Methods

    /// <summary>
    /// Creates a contributor and returns the invite token. Only its hash is stored, so it is shown once.
    /// </summary>
    public async Task<string> CreateAsync(string name, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);

        var token = CreateToken();

        db.Contributors.Add(new Contributor
        {
            Name = name.Trim(),
            TokenHash = Hash(token)
        });

        await db.SaveChangesAsync(ct);

        return token;
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);

        await db.Contributors
            .Where(c => c.Id == id)
            .ExecuteDeleteAsync(ct);
    }

    public async Task<bool> ExistsAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);

        return await db.Contributors.AnyAsync(c => c.Id == id, ct);
    }

    public async Task<Contributor[]> GetAllAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);

        return await db.Contributors
            .OrderBy(c => c.Name)
            .ThenBy(c => c.CreatedAt)
            .ToArrayAsync(ct);
    }

    public async Task<Contributor?> RedeemAsync(string token, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);

        var hash = Hash(token);

        return await db.Contributors.FirstOrDefaultAsync(c => c.TokenHash == hash, ct);
    }

    /// <summary>
    /// Replaces the invite token. The previous link stops working, existing sessions stay valid.
    /// </summary>
    public async Task<string> RenewAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);

        var contributor = await db.Contributors.FindAsync([id], ct)
            ?? throw new InvalidOperationException("Contributor not found.");

        var token = CreateToken();
        contributor.TokenHash = Hash(token);

        await db.SaveChangesAsync(ct);

        return token;
    }

    #endregion Public Methods

    #region Private Methods

    private static string CreateToken() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    #endregion Private Methods
}
