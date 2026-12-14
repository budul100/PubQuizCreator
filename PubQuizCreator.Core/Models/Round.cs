namespace PubQuizCreator.Core.Models;

public class Round
{
    #region Public Properties

    public Guid Id { get; set; } = Guid.NewGuid();

    // Derived from the categories: only a round consisting of tiebreaker slots counts
    public bool IsTiebreaker => Slots.Count > 0
        && Slots.All(s => (s.Category ?? s.Question?.Category)?.IsTiebreaker == true);

    public int Position { get; set; }

    public Quiz Quiz { get; set; } = null!;

    public Guid QuizId { get; set; }

    public List<RoundSlot> Slots { get; set; } = [];

    public string? Title { get; set; }

    #endregion Public Properties
}
