using PubQuizCreator.Core.Models;

namespace PubQuizCreator.Services.Helpers;

public static class QuestionExtensions
{
    #region Public Methods

    // Assignable to a new slot: usable, not planned in an open quiz, and unused or reusable
    public static IQueryable<Question> WhereAssignable(this IQueryable<Question> questions,
        IQueryable<RoundSlot> slots)
    {
        return questions
            .Where(q => !q.IsUnusable
                && q.CategoryId != null
                && !slots.Any(s => s.QuestionId == q.Id
                    && (!s.Round.Quiz.IsCompleted
                        || !q.AllowReuse)));
    }

    // Unused: not part of a completed quiz, or explicitly released for reuse
    public static IQueryable<Question> WhereUnused(this IQueryable<Question> questions,
        IQueryable<RoundSlot> slots)
    {
        return questions
            .Where(q => q.AllowReuse
                || !slots.Any(s => s.QuestionId == q.Id
                    && s.Round.Quiz.IsCompleted));
    }

    // Projection leaves out the embedding vector (about 4 KB per row), which listings never need
    public static IQueryable<Question> WithoutEmbedding(this IQueryable<Question> questions)
    {
        return questions
            .Select(q => new Question
            {
                AllowReuse = q.AllowReuse,
                Answer = q.Answer,
                AnswerDescription = q.AnswerDescription,
                Category = q.Category,
                CategoryId = q.CategoryId,
                CreatedAt = q.CreatedAt,
                Description = q.Description,
                Id = q.Id,
                IsTimeSensitive = q.IsTimeSensitive,
                IsUnusable = q.IsUnusable,
                MediaFile = q.MediaFile,
                MediaType = q.MediaType,
                Text = q.Text
            });
    }

    #endregion Public Methods
}
