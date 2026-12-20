using Microsoft.AspNetCore.Components.Routing;
using PubQuizCreator.Core;
using PubQuizCreator.Services.Data;
using PubQuizCreator.Web.Helpers;

namespace PubQuizCreator.Web.Shared.Main;

public partial class MainLayout
{
    #region Private Fields

    private readonly CancellationTokenSource cts = new();

    private string currentPath = "";
    private bool isContributor;
    private int missingQuestions;
    private PeriodicTimer? timer;

    #endregion Private Fields

    #region Public Methods

    public void Dispose()
    {
        Nav.LocationChanged -= OnLocationChanged;
        StateService.OnDataChanged -= OnDataChanged;
        StateService.OnStatusChanged -= OnStatusChanged;

        cts.Cancel();
        cts.Dispose();

        timer?.Dispose();
        timer = null;

        GC.SuppressFinalize(this);
    }

    #endregion Public Methods

    #region Protected Methods

    protected override void OnAfterRender(bool firstRender)
    {
        if (!firstRender
            || isContributor)
        {
            return;
        }

        timer = new PeriodicTimer(TimeSpan.FromSeconds(Constants.OllamaStatusPollIntervalSeconds));
        _ = PollOllamaAsync();
    }

    protected override async Task OnInitializedAsync()
    {
        // Contributors get a bare layout, the admin status checks are skipped for them
        var state = await AuthState.GetAuthenticationStateAsync();
        isContributor = state.User.IsInRole(AuthNames.RoleContributor);
        if (isContributor)
        {
            return;
        }

        currentPath = GetPath();

        Nav.LocationChanged += OnLocationChanged;
        StateService.OnDataChanged += OnDataChanged;
        StateService.OnStatusChanged += OnStatusChanged;

        // The first check runs before the first render, so every component starts with the real status
        await StateService.CheckOllamaAsync(cts.Token);
        await RefreshDeficitAsync();
    }

    #endregion Protected Methods

    #region Private Methods

    private string GetPath() => new Uri(Nav.Uri).AbsolutePath;

    private void OnDataChanged() => _ = InvokeAsync(RefreshAndRenderAsync);

    // Query changes (e.g. while typing in the search box) do not reload the coverage
    private void OnLocationChanged(object? sender, LocationChangedEventArgs e)
    {
        var path = GetPath();
        if (path == currentPath)
        {
            return;
        }

        currentPath = path;
        OnDataChanged();
    }

    private void OnStatusChanged() => _ = InvokeAsync(StateHasChanged);

    private async Task PollOllamaAsync()
    {
        try
        {
            while (timer != null && await timer.WaitForNextTickAsync(cts.Token))
            {
                await InvokeAsync(() => StateService.CheckOllamaAsync(cts.Token));
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
        {
            // Expected on circuit teardown, swallow cleanly
        }
    }

    private async Task RefreshAndRenderAsync()
    {
        await RefreshDeficitAsync();
        StateHasChanged();
    }

    private async Task RefreshDeficitAsync()
    {
        var coverage = await QuizService.GetCoverageAsync();
        missingQuestions = coverage.Where(c => !c.IsCoveredQuestions).Sum(c => c.QuestionsOpen);
    }

    #endregion Private Methods
}
