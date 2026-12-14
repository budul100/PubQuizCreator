using System.Text.RegularExpressions;

namespace PubQuizCreator.Services.Helpers;

public static partial class Typography
{
    #region Public Methods

    // Turns paired double quotes into German quotes. Unpaired ones (e.g. an inch sign) stay untouched.
    public static string ToGermanQuotes(string? text)
    {
        return string.IsNullOrEmpty(text)
            ? string.Empty
            : QuotedRegex().Replace(
                input: text,
                replacement: "\u201E${content}\u201C");
    }

    #endregion Public Methods

    #region Private Methods

    // Opening: not preceded by a letter or digit. Content must not start or end with a space.
    [GeneratedRegex("(?<![\\p{L}\\p{N}])[\"\u201C\u201D\u201E](?=\\S)(?<content>[^\"\u201C\u201D\u201E\r\n]*?\\S)[\"\u201C\u201D\u201E]")]
    private static partial Regex QuotedRegex();

    #endregion Private Methods
}
