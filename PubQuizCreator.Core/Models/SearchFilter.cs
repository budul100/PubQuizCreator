namespace PubQuizCreator.Core.Models;

public record SearchFilter(
    string Text,
    bool OnlyUsable,
    bool OnlyUnused);
