namespace PubQuizCreator.Core.Models;

public record QuizSummary(
    Guid Id,
    string Title,
    DateOnly Date,
    bool IsCompleted,
    int TotalSlots,
    int OpenSlots);
