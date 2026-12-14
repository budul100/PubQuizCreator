using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Pgvector;
using Pgvector.EntityFrameworkCore;
using PubQuizCreator.Core;
using PubQuizCreator.Core.Interfaces;
using PubQuizCreator.Core.Models;
using PubQuizCreator.Data;
using PubQuizCreator.Services.Helpers;

namespace PubQuizCreator.Services.Data;

public class SearchService(IDbContextFactory<AppDbContext> dbFactory, IEmbeddingService embeddingService,
    ILogger<SearchService> logger)
{
    #region Public Methods

    // Questions with a similar meaning which the text search did not find. Null if the search is not available.
    public async Task<QuestionEntry[]?> FindRelatedAsync(SearchFilter filter, Guid[] excludedIds,
        CancellationToken ct = default)
    {
        Vector vector;

        try
        {
            vector = new Vector(await embeddingService.GetEmbeddingAsync(
                text: filter.Text,
                ct: ct));
        }
        catch (Exception ex) when (!ct.IsCancellationRequested
            && ex is HttpRequestException
                or TaskCanceledException
                or InvalidOperationException)
        {
            logger.LogWarning(ex, "Semantic search failed for '{Text}'.", filter.Text);
            return null;
        }

        await using var db = await dbFactory.CreateDbContextAsync(ct);

        var questions = await GetQuestions(
            db: db,
            filter: filter)
            .Where(q => q.Embedding != null
                && !excludedIds.Contains(q.Id)
                && q.Embedding!.L2Distance(vector) < Constants.SemanticDistanceMax)
            .OrderBy(q => q.Embedding!.L2Distance(vector))
            .Take(Constants.SemanticHitCount)
            .WithoutEmbedding().ToArrayAsync(ct);

        return await QuestionEntries.CreateAsync(
            db: db,
            questions: questions,
            ct: ct);
    }

    public async Task<SearchResult> SearchAsync(SearchFilter filter, int questionLimit, int ideaLimit,
        int quizLimit, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);

        var pattern = LikePattern.Contains(filter.Text);

        var questionQuery = GetQuestions(
            db: db,
            filter: filter)
            .Where(q => EF.Functions.ILike(q.Text, pattern)
                || EF.Functions.ILike(q.Description, pattern)
                || EF.Functions.ILike(q.Answer, pattern)
                || EF.Functions.ILike(q.AnswerDescription, pattern));

        // A processed idea already became a question, so it counts as used
        var ideaQuery = db.Ideas
            .AsNoTracking()
            .Where(i => EF.Functions.ILike(i.Text, pattern)
                && (!filter.OnlyUnused || !i.IsProcessed));

        var quizQuery = db.Quizzes
            .Where(q => EF.Functions.ILike(q.Title, pattern)
                || q.Rounds.Any(r => r.Title != null && EF.Functions.ILike(r.Title, pattern)));

        var questions = await questionQuery
            .OrderByDescending(q => q.CreatedAt)
            .Take(questionLimit)
            .WithoutEmbedding().ToArrayAsync(ct);

        var entries = await QuestionEntries.CreateAsync(
            db: db,
            questions: questions,
            ct: ct);

        var ideas = await ideaQuery
            .Include(i => i.Category)
            .OrderBy(i => i.IsProcessed)
            .ThenByDescending(i => i.CreatedAt)
            .Take(ideaLimit).ToArrayAsync(ct);

        var quizzes = await quizQuery
            .OrderByDescending(q => q.Date)
            .Take(quizLimit)
            .ToSummaries().ToArrayAsync(ct);

        return new SearchResult(
            Questions: entries,
            QuestionCount: await questionQuery.CountAsync(ct),
            Ideas: ideas,
            IdeaCount: await ideaQuery.CountAsync(ct),
            Quizzes: quizzes,
            QuizCount: await quizQuery.CountAsync(ct));
    }

    #endregion Public Methods

    #region Private Methods

    private static IQueryable<Question> GetQuestions(AppDbContext db, SearchFilter filter)
    {
        var result = db.Questions
            .AsNoTracking()
            .Where(q => !filter.OnlyUsable || !q.IsUnusable);

        if (filter.OnlyUnused)
        {
            result = result.WhereUnused(db.RoundSlots);
        }

        return result;
    }

    #endregion Private Methods
}
