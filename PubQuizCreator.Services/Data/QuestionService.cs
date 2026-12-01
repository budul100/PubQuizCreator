using Microsoft.EntityFrameworkCore;
using Pgvector;
using Pgvector.EntityFrameworkCore;
using PubQuizCreator.Core;
using PubQuizCreator.Core.Interfaces;
using PubQuizCreator.Core.Models;
using PubQuizCreator.Core.Types;
using PubQuizCreator.Data;

namespace PubQuizCreator.Services.Data
{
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
                    throw new InvalidOperationException("CategoryId must be set for usable questions.");

                if (string.IsNullOrWhiteSpace(question.Answer))
                    throw new InvalidOperationException("Answer must not be empty for usable questions.");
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
            if (question == null) return;

            db.Questions.Remove(question);
            await db.SaveChangesAsync(ct);
        }

        public async Task<List<Similar>> FindSimilarsAsync(string text1, string? text2, Guid excludeId, int topN = 5,
            CancellationToken ct = default)
        {
            var texts = new[] { text1, text2 }
                .Where(t => !string.IsNullOrWhiteSpace(t)
                    && t.Length >= Constants.SimilaritySearchLengthMin)
                .Distinct().ToList();

            if (texts.Count == 0)
                return [];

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
                    .ToListAsync(ct);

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
                .Select(kv => new Similar(kv.Key, kv.Value.Text, kv.Value.Answer, kv.Value.MinDistance)).ToList();
        }

        public async Task<Question?> GetAsync(Guid id, CancellationToken ct = default)
        {
            await using var db = await dbFactory.CreateDbContextAsync(ct);

            return await db.Questions
                .Include(q => q.Category)
                .FirstOrDefaultAsync(q => q.Id == id, ct);
        }

        public async Task<List<Question>> GetAvailableAsync(Guid? categoryId, CancellationToken ct = default)
        {
            await using var db = await dbFactory.CreateDbContextAsync(ct);

            var query = db.Questions
                .Where(q => !q.IsUnusable
                    && q.CategoryId != null
                    && (q.AllowReuse || !db.RoundSlots.Any(s => s.QuestionId == q.Id)));

            if (categoryId != null
                && categoryId != Guid.Empty)
            {
                query = query.Where(q => q.CategoryId == categoryId);
            }

            // Projection leaves out the embedding vector (about 4 KB per row), which listings never need
            return await query
                .OrderByDescending(q => q.CreatedAt)
                .Select(q => new Question
                {
                    AllowReuse = q.AllowReuse,
                    Answer = q.Answer,
                    Category = q.Category,
                    CategoryId = q.CategoryId,
                    CreatedAt = q.CreatedAt,
                    Description = q.Description,
                    Id = q.Id,
                    IsUnusable = q.IsUnusable,
                    MediaFile = q.MediaFile,
                    MediaType = q.MediaType,
                    Text = q.Text
                })
                .AsNoTracking().ToListAsync(ct);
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
            CategoryFilter filterMode, Guid? categoryId, bool showUsed, string? search, CancellationToken ct = default)
        {
            await using var db = await dbFactory.CreateDbContextAsync(ct);

            var query = db.Questions
                .Include(q => q.Category)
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
                query = query.Where(q => q.AllowReuse
                    || !db.RoundSlots.Any(s => s.QuestionId == q.Id && s.Round.Quiz.IsCompleted));
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var pattern = $"%{EscapeLike(search)}%";

                query = query.Where(q => EF.Functions.ILike(q.Text, pattern)
                    || EF.Functions.ILike(q.Description, pattern)
                    || EF.Functions.ILike(q.Answer, pattern));
            }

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
                .ToListAsync(ct);

            // --- Usage info only for this page ---
            var ids = questions.Select(q => q.Id).ToHashSet();

            var slots = await db.RoundSlots
                .Where(s => s.QuestionId != null && ids.Contains(s.QuestionId!.Value))
                .Include(s => s.Round).ThenInclude(r => r.Quiz)
                .Select(s => new { s.QuestionId, s.Round.Quiz.Title, s.Round.Quiz.Date, s.Round.Quiz.IsCompleted })
                .ToListAsync(ct);

            var usageMap = slots
                .GroupBy(s => s.QuestionId!.Value)
                .ToDictionary(
                    g => g.Key,
                    g => new Usage(
                        QuizInfo: string.Join(", ", g.Select(s => $"{s.Title} ({s.Date:dd.MM.yyyy})").Distinct()),
                        LastUsedDate: g.Max(s => s.Date),
                        IsCompleted: g.Any(s => s.IsCompleted)));

            var rows = questions.Select(q =>
            {
                var usage = usageMap.GetValueOrDefault(q.Id);

                return new QuestionEntry
                {
                    IsUsed = usage?.IsCompleted ?? false,
                    Question = q,
                    LastUsedDate = usage?.LastUsedDate,
                    UsedInQuiz = usage?.QuizInfo
                };
            }).ToList();

            return (rows, total);
        }

        public async Task<List<Tally>> GetTalliesOpenAsync(CancellationToken ct = default)
        {
            await using var db = await dbFactory.CreateDbContextAsync(ct);

            var categories = await db.Categories
                .Where(c => !c.IsHidden)
                .OrderBy(c => c.Name)
                .ToListAsync(ct);

            var assignedIds = (await db.RoundSlots
                .Where(s => s.QuestionId != null)
                .Select(s => s.QuestionId!.Value)
                .Distinct()
                .ToListAsync(ct)).ToHashSet();

            var relevants = await db.Questions
                .Where(q => !q.IsUnusable
                    && !q.Category!.IsHidden
                    && q.CategoryId.HasValue
                    && !assignedIds.Contains(q.Id))
                .GroupBy(q => q.CategoryId)
                .Select(g => new { CategoryId = g.Key, Count = g.Count() })
                .ToListAsync(ct);

            var map = relevants.ToDictionary(
                x => x.CategoryId!.Value,
                x => x.Count);

            return categories
                .Select(c => new Tally(
                    category: c,
                    count: map.GetValueOrDefault(c.Id, 0)))
                .OrderByDescending(t => t.Count)
                .ThenBy(t => t.Category?.Name).ToList();
        }

        public async Task<List<Tally>> GetTalliesTotalAsync(CancellationToken ct = default)
        {
            await using var db = await dbFactory.CreateDbContextAsync(ct);

            var categories = await db.Categories
                .Where(c => !c.IsHidden)
                .OrderBy(c => c.Name)
                .ToListAsync(ct);

            var relevants = await db.Questions
                .Where(q => !q.IsUnusable
                    && q.CategoryId.HasValue
                    && !q.Category!.IsHidden)
                .GroupBy(q => q.CategoryId)
                .Select(g => new
                {
                    CategoryId = g.Key,
                    Count = g.Count()
                })
                .ToListAsync(ct);

            var map = relevants.ToDictionary(
                x => x.CategoryId!.Value,
                x => x.Count);

            return categories
                .Select(c => new Tally(
                    category: c,
                    count: map.GetValueOrDefault(c.Id, 0)))
                .OrderByDescending(t => t.Count)
                .ThenBy(t => t.Category?.Name).ToList();
        }

        public async Task UpdateAsync(Question question, CancellationToken ct = default)
        {
            if (!question.IsUnusable && string.IsNullOrWhiteSpace(question.Answer))
                throw new InvalidOperationException("Answer must not be empty for usable questions.");

            await using var db = await dbFactory.CreateDbContextAsync(ct);

            var existing = await db.Questions.FindAsync([question.Id], ct)
                ?? throw new InvalidOperationException("Question not found.");

            var previousInput = BuildEmbeddingInput(existing);

            existing.Text = question.Text;
            existing.Description = question.Description;
            existing.Answer = question.Answer;
            existing.CategoryId = question.CategoryId;
            existing.MediaFile = question.MediaFile;
            existing.MediaType = question.MediaType;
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

            await db.RoundSlots
                .Where(s => s.QuestionId == question.Id)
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

        private static string EscapeLike(string value)
        {
            // Backslash is the default escape character of PostgreSQL LIKE and ILIKE
            return value
                .Replace("\\", "\\\\")
                .Replace("%", "\\%")
                .Replace("_", "\\_");
        }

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
}
