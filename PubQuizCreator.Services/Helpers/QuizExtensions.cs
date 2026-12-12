using PubQuizCreator.Core.Models;

namespace PubQuizCreator.Services.Helpers;

public static class QuizExtensions
{
    #region Public Methods

    public static IQueryable<QuizSummary> ToSummaries(this IQueryable<Quiz> quizzes)
    {
        return quizzes
            .Select(q => new QuizSummary(
                q.Id,
                q.Title,
                q.Date,
                q.IsCompleted,
                q.Rounds.SelectMany(r => r.Slots).Count(),
                q.Rounds.SelectMany(r => r.Slots).Count(s => s.QuestionId == null)));
    }

    #endregion Public Methods
}
