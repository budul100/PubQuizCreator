using Microsoft.EntityFrameworkCore;
using PubQuizCreator.Core.Models;
using PubQuizCreator.Data;

namespace PubQuizCreator.Services.Helpers;

internal static class QuestionEntries
{
    #region Public Methods

    public static async Task<QuestionEntry[]> CreateAsync(AppDbContext db, IReadOnlyList<Question> questions,
        CancellationToken ct)
    {
        var ids = questions.Select(q => q.Id).ToArray();

        var slots = await db.RoundSlots
            .Where(s => s.QuestionId != null && ids.Contains(s.QuestionId!.Value))
            .Select(s => new { s.QuestionId, s.Round.Quiz.Title, s.Round.Quiz.Date, s.Round.Quiz.IsCompleted })
            .ToArrayAsync(ct);

        var usages = slots
            .GroupBy(s => s.QuestionId!.Value)
            .ToDictionary(
                keySelector: g => g.Key,
                elementSelector: g => new Usage(
                    QuizInfo: string.Join(
                        separator: ", ",
                        values: g.Select(s => $"{s.Title} ({s.Date:dd.MM.yyyy})").Distinct()),
                    LastUsedDate: g.Max(s => s.Date),
                    IsCompleted: g.Any(s => s.IsCompleted)));

        return questions
            .Select(q => Create(
                question: q,
                usage: usages.GetValueOrDefault(q.Id))).ToArray();
    }

    #endregion Public Methods

    #region Private Methods

    private static QuestionEntry Create(Question question, Usage? usage) => new()
    {
        IsUsed = usage?.IsCompleted ?? false,
        LastUsedDate = usage?.LastUsedDate,
        Question = question,
        UsedInQuiz = usage?.QuizInfo
    };

    #endregion Private Methods
}
