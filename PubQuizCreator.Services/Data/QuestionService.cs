using Microsoft.EntityFrameworkCore;
using Pgvector;
using Pgvector.EntityFrameworkCore;
using PubQuizCreator.Core;
using PubQuizCreator.Core.Interfaces;
using PubQuizCreator.Core.Models;
using PubQuizCreator.Core.Types;
using PubQuizCreator.Data;
using PubQuizCreator.Services.Helpers;

namespace PubQuizCreator.Services.Data;

public class QuestionService(IDbContextFactory<AppDbContext> dbFactory, IEmbeddingService embeddingService)
{
    #region Public Methods

    public static string BuildEmbeddingInput(Question q) => string.Join(
        separator: " ",
        values: new[] { q.Text.Trim(), q.Answer.Trim() }
            .Where(s => !string.IsNullOrEmpty(s)));

    public async Task<Question> CreateAsync(Question question, CancellationToken ct = default)
    {
        if (!question.IsUnusable)
        {
            if (question.CategoryId == null)
            {
                throw new InvalidOperationException("CategoryId must be set for usable questions.");
            }

            if (string.IsNullOrWhiteSpace(question.Answer))
            {
                throw new InvalidOperationException("Answer must not be empty for usable questions.");
            }
        }

        var text = BuildEmbeddingInput(question);

        if (!string.IsNullOrWhiteSpace(text))
        {
            question.Embedding = await TryGetVectorAsync(
                text: text,
                ct: ct);
        }

        await using var db = await dbFactory.CreateDbContextAsync(ct);

        db.Questions.Add(question);
        await db.SaveChangesAsync(ct);

        return question;
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);

        var question = await db.Questions.FindAsync([id], ct);
        if (question == null)
        {
            return;
        }

        var isUsed = await db.RoundSlots.AnyAsync(s => s.QuestionId == id && s.Round.Quiz.IsCompleted, ct);
        if (isUsed)
        {
            throw new InvalidOperationException("The question is part of a completed quiz and cannot be deleted.");
        }

        // Open quizzes get an empty slot back, otherwise the foreign key blocks the deletion
        var slots = await db.RoundSlots
            .Where(s => s.QuestionId == id)
            .ToArrayAsync(ct);

        foreach (var slot in slots)
        {
            slot.QuestionId = null;
        }

        db.Questions.Remove(question);
        await db.SaveChangesAsync(ct);
    }

    public async Task<Similar[]> FindSimilarsAsync(string text1, string? text2, Guid excludeId, int topN = 5,
        CancellationToken ct = default)
    {
        var texts = new[] { text1, text2 }
            .Where(t => !string.IsNullOrWhiteSpace(t)
                && t.Length >= Constants.SimilaritySearchLengthMin)
            .Distinct().ToArray();

        if (texts.Length == 0)
        {
            return [];
        }

        var queryVectors = new List<Vector>();
        foreach (var t in texts)
        {
            var vector = await embeddingService.GetEmbeddingAsync(
                text: t!,
                ct: ct);
            queryVectors.Add(new Vector(vector));
        }

        await using var db = await dbFactory.CreateDbContextAsync(ct);

        // Determine the best (smallest) distance for each existing question to one of our search vectors
        // For a small number of search vectors (1–2), this can be solved directly in LINQ or through two small queries
        var candidates = new Dictionary<Guid, (string Text, string Answer, double MinDistance)>();

        foreach (var qv in queryVectors)
        {
            var matches = await db.Questions
                .Where(q => q.Id != excludeId && q.Embedding != null)
                .OrderBy(q => q.Embedding!.L2Distance(qv))
                .Take(topN)
                .Select(q => new { q.Id, q.Text, q.Answer, Distance = q.Embedding!.L2Distance(qv) })
                .ToArrayAsync(ct);

            foreach (var m in matches)
            {
                if (!candidates.TryGetValue(m.Id, out var current) || m.Distance < current.MinDistance)
                {
                    candidates[m.Id] = (m.Text, m.Answer, m.Distance);
                }
            }
        }

        return candidates
            .OrderBy(kv => kv.Value.MinDistance)
            .Take(topN)
            .Select(kv => new Similar(kv.Key, kv.Value.Text, kv.Value.Answer, kv.Value.MinDistance)).ToArray();
    }

    public async Task<Question?> GetAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);

        return await db.Questions
            .Include(q => q.Category)
            .FirstOrDefaultAsync(q => q.Id == id, ct);
    }

    public async Task<Question[]> GetAvailableAsync(Guid? categoryId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);

        var query = db.Questions
            .WhereAssignable(db.RoundSlots);

        if (categoryId != null
            && categoryId != Guid.Empty)
        {
            query = query.Where(q => q.CategoryId == categoryId);
        }

        return await query
            .OrderByDescending(q => q.IsTimeSensitive)
            .ThenByDescending(q => q.CreatedAt)
            .WithoutEmbedding()
            .AsNoTracking().ToArrayAsync(ct);
    }

    public async Task<Dictionary<Guid, int>> GetCountByCategoryAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);

        return await db.Questions
            .Where(q => !q.IsUnusable && q.CategoryId != null)
            .GroupBy(q => q.CategoryId!.Value)
            .Select(g => new { CategoryId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.CategoryId, x => x.Count, ct);
    }

    public async Task<(List<QuestionEntry> Items, int TotalCount)> GetPagedAsync(int page, int pageSize,
        CategoryFilter filterMode, Guid? categoryId, bool showUsed, TiebreakerFilter tiebreaker, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);

        var query = db.Questions
            .AsNoTracking();

        // --- Filter ---
        query = filterMode switch
        {
            CategoryFilter.Unusable => query.Where(q => q.IsUnusable),
            CategoryFilter.AllIncludingHidden => query.Where(q => !q.IsUnusable),
            CategoryFilter.Specific => query.Where(q => !q.IsUnusable && q.CategoryId == categoryId),

            _ => query.Where(q => !q.IsUnusable && (q.Category == null || !q.Category.IsHidden))
        };

        if (!showUsed && filterMode != CategoryFilter.Unusable)
        {
            query = query.WhereUnused(db.RoundSlots);
        }

        query = query.WhereTiebreaker(
            slots: db.RoundSlots,
            filter: tiebreaker);

        // --- Count (before paging) ---
        var total = await query.CountAsync(ct);

        // --- Sort ---
        var sorted = query
            .OrderBy(q => q.IsUnusable ? 1 : 0)
            .ThenBy(q => q.Category != null ? q.Category.Name : "")
            .ThenByDescending(q =>
                db.RoundSlots
                    .Where(s => s.QuestionId == q.Id && s.Round.Quiz.IsCompleted)
                    .Max(s => s.Round.Quiz.Date))
            .ThenByDescending(q =>
                db.RoundSlots
                    .Where(s => s.QuestionId == q.Id && s.Round.Quiz.IsCompleted)
                    .Max(s => s.Round.Position))
            .ThenBy(q => q.Text);

        // --- Page ---
        var questions = await sorted
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .WithoutEmbedding().ToArrayAsync(ct);

        // --- Usage info only for this page ---
        var entries = await QuestionEntries.CreateAsync(
            db: db,
            questions: questions,
            ct: ct);

        return (entries.ToList(), total);
    }

    public async Task<Tally[]> GetTalliesOpenAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);

        var categories = await db.Categories
            .Where(c => !c.IsHidden)
            .OrderBy(c => c.Name)
            .ToArrayAsync(ct);

        var relevants = await db.Questions
            .WhereAssignable(db.RoundSlots)
            .Where(q => !q.Category!.IsHidden)
            .GroupBy(q => q.CategoryId)
            .Select(g => new { CategoryId = g.Key, Count = g.Count() })
            .ToArrayAsync(ct);

        var map = relevants.ToDictionary(
            x => x.CategoryId!.Value,
            x => x.Count);

        return categories
            .Select(c => new Tally(
                category: c,
                count: map.GetValueOrDefault(c.Id, 0)))
            .OrderByDescending(t => t.Count)
            .ThenBy(t => t.Category?.Name).ToArray();
    }

    public async Task<Guid[]> GetTiebreakerIdsAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);

        return await db.Questions
            .WhereTiebreaker(
                slots: db.RoundSlots,
                filter: TiebreakerFilter.Only)
            .Select(q => q.Id)
            .ToArrayAsync(ct);
    }

    public async Task UpdateAsync(Question question, CancellationToken ct = default)
    {
        if (!question.IsUnusable && string.IsNullOrWhiteSpace(question.Answer))
        {
            throw new InvalidOperationException("Answer must not be empty for usable questions.");
        }

        await using var db = await dbFactory.CreateDbContextAsync(ct);

        var existing = await db.Questions.FindAsync([question.Id], ct)
            ?? throw new InvalidOperationException("Question not found.");

        var previousInput = BuildEmbeddingInput(existing);

        existing.Text = question.Text;
        existing.Description = question.Description;
        existing.Answer = question.Answer;
        existing.AnswerDescription = question.AnswerDescription;
        existing.CategoryId = question.CategoryId;
        existing.MediaFile = question.MediaFile;
        existing.MediaType = question.MediaType;
        existing.IsTimeSensitive = question.IsTimeSensitive;
        existing.IsUnusable = question.IsUnusable;
        existing.AllowReuse = question.AllowReuse;

        var input = BuildEmbeddingInput(existing);

        if (string.IsNullOrWhiteSpace(input))
        {
            existing.Embedding = null;
        }
        else if (existing.Embedding == null
            || input != previousInput)
        {
            // A stale vector would produce wrong similarity hits, so it is reset when Ollama is unavailable
            existing.Embedding = await TryGetVectorAsync(
                text: input,
                ct: ct);
        }

        await db.SaveChangesAsync(ct);

        // Completed quizzes keep the category they were played with
        await db.RoundSlots
            .Where(s => s.QuestionId == question.Id && !s.Round.Quiz.IsCompleted)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.CategoryId, existing.CategoryId), ct);
    }

    public async Task UpdateReuseAsync(Guid id, bool value, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);

        await db.Questions
            .Where(q => q.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(q => q.AllowReuse, value), ct);
    }

    #endregion Public Methods

    #region Private Methods

    private async Task<Vector?> TryGetVectorAsync(string text, CancellationToken ct)
    {
        try
        {
            var vector = await embeddingService.GetEmbeddingAsync(
                text: text,
                ct: ct);

            return new Vector(vector);
        }
        catch (Exception ex) when (ex is HttpRequestException
            or TaskCanceledException
            or OperationCanceledException
            or InvalidOperationException)
        {
            // Ollama unavailable or returned an unusable response, so the question is saved without embedding
            return null;
        }
    }

    #endregion Private Methods
}
