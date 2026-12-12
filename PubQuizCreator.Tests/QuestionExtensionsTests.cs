using PubQuizCreator.Core.Models;
using PubQuizCreator.Services.Helpers;
using Xunit;

namespace PubQuizCreator.Tests;

public class QuestionExtensionsTests
{
    #region Public Methods

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, true, true)]
    public void WhereAssignable_QuestionInSlot_DependsOnQuizAndReuse(bool isCompleted, bool allowReuse,
        bool expected)
    {
        var question = new Question { AllowReuse = allowReuse, CategoryId = Guid.NewGuid() };
        var slot = new RoundSlot
        {
            QuestionId = question.Id,
            Round = new Round { Quiz = new Quiz { IsCompleted = isCompleted } }
        };

        var result = new[] { question }.AsQueryable()
            .WhereAssignable(new[] { slot }.AsQueryable());

        Assert.Equal(
            expected: expected,
            actual: result.Any());
    }

    [Fact]
    public void WhereAssignable_UnassignedQuestion_IsReturned()
    {
        var question = new Question { CategoryId = Guid.NewGuid() };

        var result = new[] { question }.AsQueryable()
            .WhereAssignable(Array.Empty<RoundSlot>().AsQueryable());

        Assert.Single(result);
    }

    #endregion Public Methods
}
