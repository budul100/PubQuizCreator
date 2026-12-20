using PubQuizCreator.Core.Models;
using PubQuizCreator.Services.Helpers;
using Xunit;

namespace PubQuizCreator.Tests;

public class QuizExtensionsTests
{
    #region Public Methods

    [Fact]
    public void ToSummaries_FilledAndOpenSlots_AreCounted()
    {
        var quiz = new Quiz
        {
            Rounds =
            [
                new Round { Slots = [new RoundSlot { QuestionId = Guid.NewGuid() }, new RoundSlot()] },
                new Round { Slots = [new RoundSlot()] }
            ]
        };

        var result = new[] { quiz }.AsQueryable()
            .ToSummaries().Single();

        Assert.Equal(3, result.TotalSlots);
        Assert.Equal(2, result.OpenSlots);
        Assert.Equal(0, result.TotalTiebreakers);
        Assert.Equal(0, result.OpenTiebreakers);
    }

    [Fact]
    public void ToSummaries_TiebreakerSlots_AreCountedSeparately()
    {
        var tiebreaker = new Category { IsTiebreaker = true };
        var quiz = new Quiz
        {
            Rounds =
            [
                new Round { Slots = [new RoundSlot { QuestionId = Guid.NewGuid() }, new RoundSlot()] },
                new Round
                {
                    Slots =
                    [
                        new RoundSlot { Category = tiebreaker, QuestionId = Guid.NewGuid() },
                        new RoundSlot { Category = tiebreaker }
                    ]
                }
            ]
        };

        var result = new[] { quiz }.AsQueryable()
            .ToSummaries().Single();

        Assert.Equal(2, result.TotalSlots);
        Assert.Equal(1, result.OpenSlots);
        Assert.Equal(2, result.TotalTiebreakers);
        Assert.Equal(1, result.OpenTiebreakers);
    }

    #endregion Public Methods
}
