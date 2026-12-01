using PubQuizCreator.Core;
using PubQuizCreator.Services.Data;

namespace PubQuizCreator.Web.Shared.Main
{
    public partial class MainLayout
    {
        #region Private Fields

        private CancellationTokenSource cts = new();
        private int missingQuestions;
        private PeriodicTimer? timer;

        #endregion Private Fields

        #region Public Methods

        public void Dispose()
        {
            StateService.OnChange -= OnStateChanged;

            cts.Cancel();
            cts.Dispose();

            timer?.Dispose();
            timer = null;
        }

        #endregion Public Methods

        #region Protected Methods

        protected override void OnAfterRender(bool firstRender)
        {
            if (!firstRender) return;

            // Ollama is checked after the first render, so a slow or unreachable server never blocks the page
            timer = new PeriodicTimer(TimeSpan.FromSeconds(Constants.OllamaStatusPollIntervalSeconds));
            _ = PollOllamaAsync();
        }

        protected override async Task OnInitializedAsync()
        {
            StateService.OnChange += OnStateChanged;
            await RefreshDeficitAsync();
        }

        #endregion Protected Methods

        #region Private Methods

        private void OnStateChanged() => InvokeAsync(async () => { await RefreshDeficitAsync(); StateHasChanged(); });

        private async Task PollOllamaAsync()
        {
            try
            {
                await InvokeAsync(() => StateService.CheckOllamaAsync(cts.Token));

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

        private async Task RefreshDeficitAsync()
        {
            var coverage = await QuizService.GetCoverageAsync();
            missingQuestions = coverage.Where(c => !c.IsCoveredQuestions).Sum(c => c.QuestionsOpen);
        }

        #endregion Private Methods
    }
}
