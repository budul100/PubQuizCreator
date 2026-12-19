using Microsoft.AspNetCore.Components;
using PubQuizCreator.Core;

namespace PubQuizCreator.Web.Shared;

public partial class AppTitle
{
    #region Public Properties

    [Parameter] public string Title { get; set; } = "";

    #endregion Public Properties

    #region Private Properties

    // Browser tab title: "<app name> - <page title>", only the app name if there is no distinct page title
    private string FullTitle => string.IsNullOrWhiteSpace(Title)
        || Title == Constants.AppName
        ? Constants.AppName
        : $"{Constants.AppName} - {Title}";

    #endregion Private Properties
}
