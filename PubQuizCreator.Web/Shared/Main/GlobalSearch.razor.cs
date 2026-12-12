using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.WebUtilities;

namespace PubQuizCreator.Web.Shared.Main;

public partial class GlobalSearch
    : IDisposable
{
    #region Private Fields

    private const string SearchPath = "/search";

    private UnidirectionalInput? input;
    private string text = string.Empty;

    #endregion Private Fields

    #region Private Properties

    private bool IsOnSearchPage => new Uri(Nav.Uri).AbsolutePath == SearchPath;

    [Inject] private NavigationManager Nav { get; set; } = null!;

    #endregion Private Properties

    #region Public Methods

    public void Dispose()
    {
        Nav.LocationChanged -= OnLocationChanged;

        GC.SuppressFinalize(this);
    }

    #endregion Public Methods

    #region Protected Methods

    protected override void OnInitialized()
    {
        Nav.LocationChanged += OnLocationChanged;
        ReadText();
    }

    #endregion Protected Methods

    #region Private Methods

    private void Navigate()
    {
        var url = QueryHelpers.AddQueryString(
            uri: SearchPath,
            name: "q",
            value: text);

        Nav.NavigateTo(
            uri: url,
            replace: IsOnSearchPage);
    }

    // Only Enter or the button open the search page, so typing alone never leaves a form with unsaved changes
    private async Task OnKeyDownAsync(KeyboardEventArgs e)
    {
        if (e.Key == "Enter")
        {
            await SearchAsync();
        }
    }

    private void OnLocationChanged(object? sender, LocationChangedEventArgs e)
    {
        ReadText();
        _ = InvokeAsync(StateHasChanged);
    }

    private Task OnTextChangedAsync(string value)
    {
        text = value;

        // On the search page the results follow the input
        if (IsOnSearchPage)
        {
            Navigate();
        }

        return Task.CompletedTask;
    }

    private void ReadText()
    {
        var query = QueryHelpers.ParseQuery(new Uri(Nav.Uri).Query);

        text = IsOnSearchPage && query.TryGetValue("q", out var value)
            ? value.ToString()
            : string.Empty;
    }

    private async Task SearchAsync()
    {
        if (!string.IsNullOrWhiteSpace(text))
        {
            Navigate();
        }
        else if (input != null)
        {
            await input.FocusAsync();
        }
    }

    #endregion Private Methods
}
