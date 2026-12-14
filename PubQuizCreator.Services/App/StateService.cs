using System.Net.Http.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using PubQuizCreator.Core;
using PubQuizCreator.Core.Types;
using PubQuizCreator.Services.App.Models;

namespace PubQuizCreator.Services.App;

public class StateService(IHttpClientFactory httpClientFactory, IConfiguration configuration,
    ToastService toastService, ILogger<StateService> logger)
{
    #region Private Fields

    private readonly string embeddingModel = configuration["Ollama:EmbeddingModel"]
        ?? Constants.EmbeddingDefaultModel;

    private readonly HttpClient httpClient = httpClientFactory.CreateClient("OllamaHealth");

    private bool checkedOnce;

    private bool modelMissingReported;

    #endregion Private Fields

    #region Public Events

    // Coverage relevant data changed, or has to be re-read
    public event Action? OnDataChanged;

    // Title or Ollama status changed, a re-render is enough
    public event Action? OnStatusChanged;

    #endregion Public Events

    #region Public Properties

    public bool IdeasOnlyTimeSensitive { get; set; }

    public Guid IdeasSelectedCategory { get; set; } = Guid.Empty;

    public int IdeasShuffleSeed { get; set; }

    public IdeaSort IdeasSort { get; set; } = IdeaSort.Newest;

    public bool OllamaOnline { get; private set; }

    public string PageTitle { get; private set; } = "";

    public Guid? QuestionsCategoryId { get; set; }

    public CategoryFilter QuestionsFilterMode { get; set; } = CategoryFilter.All;

    public int QuestionsPage { get; set; } = 1;

    public bool QuestionsShowHidden { get; set; }

    public bool QuestionsShowUsed { get; set; }

    public TiebreakerFilter QuestionsTiebreaker { get; set; }

    public bool QuizzesActiveOnly { get; set; }

    public HashSet<Guid> RoundsCollapsed { get; } = [];

    public HashSet<Guid> RoundsKnown { get; } = [];

    public bool SearchOnlyUnused { get; set; }

    public bool SearchOnlyUsable { get; set; }

    #endregion Public Properties

    #region Public Methods

    public async Task CheckOllamaAsync(CancellationToken ct = default)
    {
        var wasChecked = checkedOnce;
        var wasOnline = OllamaOnline;
        var modelMissing = false;
        var reason = "";

        try
        {
            using var response = await httpClient.GetAsync("/api/tags", ct);
            OllamaOnline = response.IsSuccessStatusCode;

            if (!OllamaOnline)
            {
                reason = $"HTTP status {(int)response.StatusCode}";
            }
            else if (!string.IsNullOrEmpty(embeddingModel))
            {
                var json = await response.Content.ReadFromJsonAsync<TagsResponse>(cancellationToken: ct);
                var modelFound = json?.Models?.Any(m =>
                    m.Name.StartsWith(embeddingModel, StringComparison.OrdinalIgnoreCase)) ?? false;

                if (!modelFound)
                {
                    OllamaOnline = false;
                    modelMissing = true;
                    reason = $"model \"{embeddingModel}\" not found";
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return;
        }
        catch (Exception ex)
        {
            OllamaOnline = false;
            reason = $"{ex.GetType().Name}: {ex.Message}";
        }

        checkedOnce = true;

        // Report a missing model once, not with every poll
        if (modelMissing
            && !modelMissingReported)
        {
            toastService.ShowError(
                $"Ollama is running, but embedding model \"{embeddingModel}\" is not available.");
        }

        modelMissingReported = modelMissing;

        // Notify only on a real change
        if (!wasChecked
            || wasOnline != OllamaOnline)
        {
            if (OllamaOnline)
            {
                logger.LogInformation("Ollama is online.");
            }
            else
            {
                logger.LogWarning("Ollama is offline: {Reason}", reason);
            }

            OnStatusChanged?.Invoke();
        }
    }

    public void NotifyDataChanged() => OnDataChanged?.Invoke();

    public void SetPageTitle(string title)
    {
        PageTitle = title;
        OnStatusChanged?.Invoke();
    }

    #endregion Public Methods
}
