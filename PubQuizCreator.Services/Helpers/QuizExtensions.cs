using PubQuizCreator.Core.Models;

namespace PubQuizCreator.Services.Helpers;

public static class QuizExtensions
{
    #region Public Methods

    // The tiebreaker condition is repeated inline, since expression trees allow neither helper methods
    // nor local functions, a slot without category falls back to the category of its question
    public static IQueryable<QuizSummary> ToSummaries(this IQueryable<Quiz> quizzes)
    {
        return quizzes
            .Select(q => new QuizSummary(
                q.Id,
                q.Title,
                q.Date,
                q.IsCompleted,
                q.Rounds.SelectMany(r => r.Slots)
                    .Count(s => !(s.Category != null
                        ? s.Category.IsTiebreaker
                        : s.Question != null && s.Question.Category != null && s.Question.Category.IsTiebreaker)),
                q.Rounds.SelectMany(r => r.Slots)
                    .Count(s => s.QuestionId == null
                        && !(s.Category != null && s.Category.IsTiebreaker)),
                q.Rounds.SelectMany(r => r.Slots)
                    .Count(s => s.Category != null
                        ? s.Category.IsTiebreaker
                        : s.Question != null && s.Question.Category != null && s.Question.Category.IsTiebreaker),
                q.Rounds.SelectMany(r => r.Slots)
                    .Count(s => s.QuestionId == null
                        && s.Category != null
                        && s.Category.IsTiebreaker)));
    }

    #endregion Public Methods
}
