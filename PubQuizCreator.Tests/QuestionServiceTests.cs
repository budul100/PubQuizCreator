using PubQuizCreator.Core.Models;
using PubQuizCreator.Services.Data;
using Xunit;

namespace PubQuizCreator.Tests;

public class QuestionServiceTests
{
    #region Public Methods

    [Fact]
    public void BuildEmbeddingInput_BothEmpty_ReturnsEmptyString()
    {
        var question = new Question { Text = "", Answer = "" };

        var result = QuestionService.BuildEmbeddingInput(question);

        Assert.Equal(string.Empty, result);
    }

    [Fact]
    public void BuildEmbeddingInput_EmptyAnswer_ReturnsTextOnly()
    {
        var question = new Question { Text = "Capital of France?", Answer = "" };

        var result = QuestionService.BuildEmbeddingInput(question);

        Assert.Equal("Capital of France?", result);
    }

    [Fact]
    public void BuildEmbeddingInput_SurroundingWhitespace_IsTrimmed()
    {
        var question = new Question { Text = "  Capital of France?  ", Answer = "  Paris " };

        var result = QuestionService.BuildEmbeddingInput(question);

        Assert.Equal("Capital of France? Paris", result);
    }

    [Fact]
    public void BuildEmbeddingInput_TextAndAnswer_ReturnsJoinedWithSpace()
    {
        var question = new Question { Text = "Capital of France?", Answer = "Paris" };

        var result = QuestionService.BuildEmbeddingInput(question);

        Assert.Equal("Capital of France? Paris", result);
    }

    #endregion Public Methods
}
