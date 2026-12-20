using PubQuizCreator.Core.Models;
using Xunit;

namespace PubQuizCreator.Tests;

public class RoundSlotTests
{
    #region Public Methods

    [Fact]
    public void IsTiebreaker_NoCategory_IsFalse()
    {
        Assert.False(new RoundSlot().IsTiebreaker);
    }

    [Fact]
    public void IsTiebreaker_SlotCategory_TakesPrecedenceOverQuestionCategory()
    {
        var slot = new RoundSlot
        {
            Category = new Category { IsTiebreaker = false },
            Question = new Question { Category = new Category { IsTiebreaker = true } }
        };

        Assert.False(slot.IsTiebreaker);
    }

    [Fact]
    public void IsTiebreaker_SlotWithoutCategory_UsesQuestionCategory()
    {
        var slot = new RoundSlot
        {
            Question = new Question { Category = new Category { IsTiebreaker = true } }
        };

        Assert.True(slot.IsTiebreaker);
    }

    #endregion Public Methods
}
