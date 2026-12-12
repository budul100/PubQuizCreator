namespace PubQuizCreator.Web.Shared.Main;

public partial class ToastVisualizer
    : IDisposable
{
    #region Private Fields

    private const int DurationInMilliseconds = 4000;

    private CancellationTokenSource? cts;
    private bool isError;
    private string message = string.Empty;
    private bool visible;

    #endregion Private Fields

    #region Public Methods

    public void Dispose()
    {
        ExportNotifier.OnWarning -= ShowWarning;
        ToastService.OnShow -= Show;
        cts?.Cancel();

        GC.SuppressFinalize(this);
    }

    #endregion Public Methods

    #region Protected Methods

    protected override void OnInitialized()
    {
        ExportNotifier.OnWarning += ShowWarning;
        ToastService.OnShow += Show;
    }

    #endregion Protected Methods

    #region Private Methods

    private void Hide()
    {
        visible = false;
    }

    // Events can arrive from other threads, so all state changes run on the renderer
    private void Show(string msg, bool error) => _ = InvokeAsync(() => ShowAsync(
        msg: msg,
        error: error));

    private async Task ShowAsync(string msg, bool error)
    {
        cts?.Cancel();
        cts = new CancellationTokenSource();
        var token = cts.Token;

        message = msg;
        isError = error;
        visible = true;
        StateHasChanged();

        try
        {
            await Task.Delay(
                millisecondsDelay: DurationInMilliseconds,
                cancellationToken: token);
        }
        catch (TaskCanceledException)
        {
            return;
        }

        Hide();
        StateHasChanged();
    }

    private void ShowWarning(string msg) => Show(
        msg: msg,
        error: true);

    #endregion Private Methods
}
