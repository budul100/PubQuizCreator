using PubQuizCreator.Services.Helpers;
using Xunit;

namespace PubQuizCreator.Tests;

public class LikePatternTests
{
    #region Public Methods

    [Theory]
    [InlineData("Paris", "%Paris%")]
    [InlineData("100%", "%100\\%%")]
    [InlineData("a_b", "%a\\_b%")]
    [InlineData("c:\\", "%c:\\\\%")]
    public void Contains_SpecialCharacters_AreEscaped(string value, string expected)
    {
        var result = LikePattern.Contains(value);

        Assert.Equal(
            expected: expected,
            actual: result);
    }

    #endregion Public Methods
}
