using Microsoft.AspNetCore.Components;
using PubQuizCreator.Core.Models;
using PubQuizCreator.Core.Types;
using PubQuizCreator.Services.App;
using PubQuizCreator.Services.Data;

namespace PubQuizCreator.Web.Shared;

public partial class CoverageCard
    : IDisposable
{
    #region Private Fields

    private List<Coverage> coverage = [];
    private bool isLoading = true;

    #endregion Private Fields

    #region Public Methods

    public void Dispose()
    {
        StateService.OnDataChanged -= OnDataChanged;

        GC.SuppressFinalize(this);
    }

    #endregion Public Methods

    #region Public Properties

    [Inject] public StateService StateService { get; set; } = null!;

    [Parameter] public CoverageMode Mode { get; set; } = CoverageMode.QuestionsToSlots;

    [Parameter] public bool NavigateToQuestions { get; set; } = false;

    [Parameter] public EventCallback<Guid> OnCategorySelected { get; set; }

    #endregion Public Properties

    #region Private Properties

    private IEnumerable<Coverage> DisplayItems => coverage
        .OrderBy(c => c.IsCoveredQuestions)
        .ThenByDescending(c => c.QuestionsOpen)
        .ThenBy(c => c.Category.Name);

    #endregion Private Properties

    #region Protected Methods

    protected override async Task OnInitializedAsync()
    {
        StateService.OnDataChanged += OnDataChanged;
        await LoadAsync();
    }

    #endregion Protected Methods

    #region Private Methods

    private async Task LoadAsync()
    {
        coverage = await QuizService.GetCoverageAsync();

        isLoading = false;
    }

    private void OnDataChanged() => _ = InvokeAsync(ReloadAsync);

    private async Task ReloadAsync()
    {
        await LoadAsync();
        StateHasChanged();
    }

    #endregion Private Methods
}
