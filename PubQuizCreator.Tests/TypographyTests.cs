using PubQuizCreator.Services.Helpers;
using Xunit;

namespace PubQuizCreator.Tests;

public class TypographyTests
{
    #region Public Methods

    [Theory]
    [InlineData("\"Faust\"", "\u201EFaust\u201C")]
    [InlineData("Wer schrieb \"Faust\"?", "Wer schrieb \u201EFaust\u201C?")]
    [InlineData("\u201CA\u201D und (\"B\")", "\u201EA\u201C und (\u201EB\u201C)")]
    [InlineData("\u201EBereits richtig\u201C", "\u201EBereits richtig\u201C")]
    [InlineData("Eine 12\" Single von \"ABBA\"", "Eine 12\" Single von \u201EABBA\u201C")]
    [InlineData("Nur ein \" Zeichen", "Nur ein \" Zeichen")]
    [InlineData("", "")]
    public void ToGermanQuotes_Text_ConvertsPairedQuotesOnly(string value, string expected)
    {
        Assert.Equal(
            expected: expected,
            actual: Typography.ToGermanQuotes(value));
    }

    #endregion Public Methods
}
