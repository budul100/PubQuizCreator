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

    private Coverage[] coverage = [];
    private bool isLoading = true;

    #endregion Private Fields

    #region Public Properties

    [Parameter] public CoverageMode Mode { get; set; } = CoverageMode.QuestionsToSlots;

    [Parameter] public bool NavigateToQuestions { get; set; } = false;

    [Parameter] public EventCallback<Guid> OnCategorySelected { get; set; }

    // Category the page is filtered by, shown separately on top
    [Parameter] public Category? SelectedCategory { get; set; }

    [Inject] public StateService StateService { get; set; } = null!;

    #endregion Public Properties

    #region Private Properties

    private IEnumerable<Coverage> DisplayItems => coverage
        .Where(c => c.Category.Id != SelectedCategory?.Id)
        .OrderBy(c => c.IsCoveredQuestions)
        .ThenByDescending(c => c.QuestionsOpen)
        .ThenBy(c => c.Category.Name);

    private Coverage? SelectedItem => coverage.FirstOrDefault(c => c.Category.Id == SelectedCategory?.Id);

    #endregion Private Properties

    #region Public Methods

    public void Dispose()
    {
        StateService.OnDataChanged -= OnDataChanged;

        GC.SuppressFinalize(this);
    }

    #endregion Public Methods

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
