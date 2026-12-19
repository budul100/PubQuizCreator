using System.Globalization;
using System.Text.Json;
using PubQuizCreator.Core.Models;

namespace PubQuizCreator.Web.Helpers;

internal static class QuizExtensions
{
    #region Private Fields

    private static readonly JsonSerializerOptions ExportJsonOptions = new()
    {
        WriteIndented = true
    };

    #endregion Private Fields

    #region Public Methods

    public static byte[] CreateJson(this Quiz quiz, IEnumerable<Round> rounds)
    {
        var date = quiz.Date.ToString(
            format: "yyyy-MM-dd",
            provider: CultureInfo.InvariantCulture);

        var export = new
        {
            title = quiz.Title,
            date,
            rounds = rounds
                .Select(r => new
                {
                    position = r.Position,
                    isTiebreaker = r.IsTiebreaker,
                    questions = r.Slots
                        .OrderBy(s => s.Position)
                        .Select(s => new
                        {
                            position = s.Position,
                            category = s.Category?.Name,
                            question = s.Question?.Text,
                            questionDescription = s.Question?.Description,
                            answer = s.Question?.Answer,
                            answerDescription = s.Question?.AnswerDescription
                        })
                })
        };

        var json = JsonSerializer.Serialize(
            value: export,
            options: ExportJsonOptions);

        return System.Text.Encoding.UTF8.GetBytes(json);
    }

    #endregion Public Methods
}
