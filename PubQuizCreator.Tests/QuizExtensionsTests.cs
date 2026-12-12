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
    }

    #endregion Public Methods
}
