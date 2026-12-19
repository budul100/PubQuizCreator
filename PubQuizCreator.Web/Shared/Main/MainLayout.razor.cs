using Microsoft.AspNetCore.Components.Routing;
using PubQuizCreator.Core;
using PubQuizCreator.Services.Data;

namespace PubQuizCreator.Web.Shared.Main;

public partial class MainLayout
{
    #region Private Fields

    private const string AppName = "Pub Quiz Creator";

    private readonly CancellationTokenSource cts = new();

    private string currentPath = "";
    private int missingQuestions;
    private PeriodicTimer? timer;

    #endregion Private Fields

    #region Private Properties

    // Browser tab title: "<app name> - <page title>", just the app name as long as a page sets no title
    private string DocumentTitle => string.IsNullOrWhiteSpace(StateService.PageTitle)
        ? AppName
        : $"{AppName} - {StateService.PageTitle}";

    #endregion Private Properties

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
        if (!firstRender)
        {
            return;
        }

        timer = new PeriodicTimer(TimeSpan.FromSeconds(Constants.OllamaStatusPollIntervalSeconds));
        _ = PollOllamaAsync();
    }

    protected override async Task OnInitializedAsync()
    {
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
