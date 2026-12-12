using Microsoft.AspNetCore.Components;
using PubQuizCreator.Core.Models;

namespace PubQuizCreator.Web.Pages.Search;

public partial class QuestionHit
{
    #region Public Properties

    [Parameter, EditorRequired] public QuestionEntry Entry { get; set; } = null!;

    [Parameter, EditorRequired] public string ReturnUrl { get; set; } = string.Empty;

    #endregion Public Properties
}
