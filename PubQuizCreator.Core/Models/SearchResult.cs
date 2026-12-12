namespace PubQuizCreator.Core.Models;

public record SearchResult(
    QuestionEntry[] Questions,
    int QuestionCount,
    Idea[] Ideas,
    int IdeaCount,
    QuizSummary[] Quizzes,
    int QuizCount);
