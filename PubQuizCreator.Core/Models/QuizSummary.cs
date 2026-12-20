namespace PubQuizCreator.Core.Models;

// TotalSlots and OpenSlots count the question slots only, tiebreaker slots are counted separately
public record QuizSummary(
    Guid Id,
    string Title,
    DateOnly Date,
    bool IsCompleted,
    int TotalSlots,
    int OpenSlots,
    int TotalTiebreakers,
    int OpenTiebreakers);
