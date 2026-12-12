namespace PubQuizCreator.Services.App;

public class ExportNotifier
{
    #region Public Events

    public event Action<string>? OnWarning;

    #endregion Public Events

    #region Public Methods

    public void Warn(string message) => OnWarning?.Invoke(message);

    #endregion Public Methods
}
