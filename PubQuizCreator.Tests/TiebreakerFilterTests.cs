using PubQuizCreator.Core.Models;
using PubQuizCreator.Core.Types;
using PubQuizCreator.Services.Helpers;
using Xunit;

namespace PubQuizCreator.Tests;

public class TiebreakerFilterTests
{
    #region Public Methods

    [Theory]
    [InlineData(TiebreakerFilter.All, new[] { "regular", "tiebreaker", "unassigned" })]
    [InlineData(TiebreakerFilter.Only, new[] { "tiebreaker" })]
    [InlineData(TiebreakerFilter.Without, new[] { "regular", "unassigned" })]
    public void WhereTiebreaker_Filter_ReturnsMatchingQuestions(TiebreakerFilter filter, string[] expected)
    {
        var regular = new Question { Text = "regular" };
        var tiebreaker = new Question { Text = "tiebreaker" };
        var unassigned = new Question { Text = "unassigned" };

        var slots = new[]
        {
            new RoundSlot { QuestionId = regular.Id, Round = new Round { IsTiebreaker = false } },
            new RoundSlot { QuestionId = tiebreaker.Id, Round = new Round { IsTiebreaker = true } }
        };

        var actual = new[] { regular, tiebreaker, unassigned }
            .AsQueryable()
            .WhereTiebreaker(
                slots: slots.AsQueryable(),
                filter: filter)
            .Select(q => q.Text).ToArray();

        Assert.Equal(
            expected: expected,
            actual: actual);
    }

    #endregion Public Methods
}
