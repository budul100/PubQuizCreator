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

    #endregion Public Methods
}
