namespace PubQuizCreator.Core.Models;

public class Contributor
{
    #region Public Properties

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public Guid Id { get; set; } = Guid.NewGuid();

    public string Name { get; set; } = "";

    public string TokenHash { get; set; } = "";

    #endregion Public Properties
}
