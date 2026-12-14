using PubQuizCreator.Core.Models;
using Xunit;

namespace PubQuizCreator.Tests;

public class RoundTests
{
    #region Public Methods

    [Theory]
    [InlineData(new bool[0], false)]
    [InlineData(new[] { true, true }, true)]
    [InlineData(new[] { true, false }, false)]
    public void IsTiebreaker_SlotCategories_RequiresAllSlots(bool[] flags, bool expected)
    {
        var round = new Round
        {
            Slots = flags
                .Select(f => new RoundSlot { Category = new Category { IsTiebreaker = f } }).ToList()
        };

        Assert.Equal(
            expected: expected,
            actual: round.IsTiebreaker);
    }

    [Fact]
    public void IsTiebreaker_SlotWithoutCategory_UsesQuestionCategory()
    {
        var question = new Question { Category = new Category { IsTiebreaker = true } };
        var round = new Round { Slots = [new RoundSlot { Question = question }] };

        Assert.True(round.IsTiebreaker);
    }

    #endregion Public Methods
}
