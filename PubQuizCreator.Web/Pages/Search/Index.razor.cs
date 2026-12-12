using Microsoft.AspNetCore.Components;
using PubQuizCreator.Core;
using PubQuizCreator.Core.Models;
using PubQuizCreator.Services.App;
using PubQuizCreator.Services.Data;

namespace PubQuizCreator.Web.Pages.Search;

public partial class Index
    : IDisposable
{
    #region Private Fields

    private CancellationTokenSource? cts;
    private int ideaLimit;
    private bool isSearchingRelated;
    private string? lastQuery;
    private int questionLimit;
    private int quizLimit;
    private QuestionEntry[]? related;
    private bool relatedFailed;
    private SearchResult? result;

    #endregion Private Fields

    #region Public Properties

    [SupplyParameterFromQuery(Name = "q")] public string? Query { get; set; }

    #endregion Public Properties

    #region Private Properties

    [Inject] private NavigationManager Nav { get; set; } = null!;

    private string ReturnUrl => new Uri(Nav.Uri).PathAndQuery;

    [Inject] private SearchService SearchService { get; set; } = null!;

    [Inject] private StateService StateService { get; set; } = null!;

    #endregion Private Properties

    #region Public Methods

    public void Dispose()
    {
        cts?.Cancel();

        GC.SuppressFinalize(this);
    }

    #endregion Public Methods

    #region Protected Methods

    protected override void OnInitialized()
    {
        StateService.SetPageTitle("Search");
    }

    protected override async Task OnParametersSetAsync()
    {
        if (Query == lastQuery)
        {
            return;
        }

        lastQuery = Query;
        ResetLimits();

        await SearchAsync();
    }

    #endregion Protected Methods

    #region Private Methods

    private void ResetLimits()
    {
        ideaLimit = Constants.SearchPreviewSize;
        questionLimit = Constants.SearchPreviewSize;
        quizLimit = Constants.SearchPreviewSize;
    }

    // A newer search cancels the running one, so late results never overwrite newer ones
    private async Task SearchAsync()
    {
        cts?.Cancel();
        cts = new CancellationTokenSource();
        var token = cts.Token;

        related = null;
        relatedFailed = false;
        isSearchingRelated = false;

        if (string.IsNullOrWhiteSpace(Query))
        {
            result = null;
            return;
        }

        var filter = new SearchFilter(
            Text: Query.Trim(),
            OnlyUsable: StateService.SearchOnlyUsable,
            OnlyUnused: StateService.SearchOnlyUnused);

        try
        {
            var found = await SearchService.SearchAsync(
                filter: filter,
                questionLimit: questionLimit,
                ideaLimit: ideaLimit,
                quizLimit: quizLimit,
                ct: token);

            if (token.IsCancellationRequested)
            {
                return;
            }

            result = found;

            await SearchRelatedAsync(
                filter: filter,
                token: token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Superseded by a newer search
        }
    }

    private async Task SearchRelatedAsync(SearchFilter filter, CancellationToken token)
    {
        if (!StateService.OllamaOnline
            || filter.Text.Length < 3)
        {
            return;
        }

        isSearchingRelated = true;
        StateHasChanged();

        var found = await SearchService.FindRelatedAsync(
            filter: filter,
            excludedIds: result!.Questions
                .Select(e => e.Question.Id).ToArray(),
            ct: token);

        if (token.IsCancellationRequested)
        {
            return;
        }

        related = found;
        relatedFailed = found == null;
        isSearchingRelated = false;
    }

    private async Task ShowAllIdeasAsync()
    {
        ideaLimit = Constants.SearchSizeMax;
        await SearchAsync();
    }

    private async Task ShowAllQuestionsAsync()
    {
        questionLimit = Constants.SearchSizeMax;
        await SearchAsync();
    }

    private async Task ShowAllQuizzesAsync()
    {
        quizLimit = Constants.SearchSizeMax;
        await SearchAsync();
    }

    #endregion Private Methods
}
