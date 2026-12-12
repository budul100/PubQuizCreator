namespace PubQuizCreator.Services.Helpers;

public static class LikePattern
{
    #region Public Methods

    public static string Contains(string value)
    {
        // Backslash is the default escape character of PostgreSQL LIKE and ILIKE
        var escaped = value
            .Replace("\\", "\\\\")
            .Replace("%", "\\%")
            .Replace("_", "\\_");

        return $"%{escaped}%";
    }

    #endregion Public Methods
}
