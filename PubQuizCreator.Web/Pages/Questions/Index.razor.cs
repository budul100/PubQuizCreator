using Microsoft.AspNetCore.Components;
using PubQuizCreator.Core;
using PubQuizCreator.Core.Models;
using PubQuizCreator.Core.Types;
using PubQuizCreator.Web.Helpers;

namespace PubQuizCreator.Web.Pages.Questions;

public partial class Index
{
    #region Private Fields

    private Category[] categories = [];
    private Dictionary<Guid, int> countByCategory = [];
    private int currentPage = 1;
    private List<QuestionEntry> entries = [];
    private Guid? filterCategoryId;
    private CategoryFilter filterMode = CategoryFilter.All;
    private bool initialized = false;
    private bool isLoading = true;
    private Guid? lastCategoryId;
    private bool showHidden = false;
    private bool showUsed = false;
    private TiebreakerFilter tiebreaker = TiebreakerFilter.All;
    private int totalCount = 0;

    #endregion Private Fields

    #region Public Properties

    [SupplyParameterFromQuery(Name = "categoryId")] public Guid? InitialCategoryId { get; set; }

    [SupplyParameterFromQuery(Name = "showUsed")] public bool InitialShowUsed { get; set; }

    #endregion Public Properties

    #region Private Properties

    private Category? SelectedCategory => filterMode == CategoryFilter.Specific
        ? categories.FirstOrDefault(c => c.Id == filterCategoryId)
        : null;

    private IEnumerable<Category> VisibleCategories => !showHidden
        ? categories.Where(c => !c.IsHidden).ToArray()
        : categories;

    #endregion Private Properties

    #region Protected Methods

    protected override async Task OnInitializedAsync()
    {
        StateService.SetPageTitle("Questions");
        isLoading = true;

        categories = await CategoryService.GetAllAsync();
        countByCategory = await QuestionService.GetCountByCategoryAsync();

        if (InitialCategoryId.HasValue
            && InitialCategoryId != Guid.Empty)
        {
            filterMode = CategoryFilter.Specific;
            filterCategoryId = InitialCategoryId.Value;
        }
        else
        {
            filterMode = StateService.QuestionsFilterMode;
            filterCategoryId = StateService.QuestionsCategoryId;
        }

        currentPage = StateService.QuestionsPage;
        showHidden = StateService.QuestionsShowHidden;
        showUsed = InitialShowUsed || StateService.QuestionsShowUsed;
        tiebreaker = StateService.QuestionsTiebreaker;

        await ReloadAsync();

        isLoading = false;
        lastCategoryId = InitialCategoryId;
        initialized = true;
    }

    protected override async Task OnParametersSetAsync()
    {
        if (!initialized)
        {
            return;
        }

        if (InitialCategoryId == lastCategoryId)
        {
            return;
        }

        lastCategoryId = InitialCategoryId;

        if (InitialCategoryId.HasValue && InitialCategoryId != Guid.Empty)
        {
            filterMode = CategoryFilter.Specific;
            filterCategoryId = InitialCategoryId.Value;
        }
        else
        {
            filterMode = CategoryFilter.All;
            filterCategoryId = null;
        }

        showUsed = InitialShowUsed;
        currentPage = 1;

        SetFilterState();
        await ReloadAsync();
    }

    #endregion Protected Methods

    #region Private Methods

    private async Task ApplyFilterAsync()
    {
        currentPage = 1;

        SetFilterState();
        await ReloadAsync();
    }

    private async Task DeleteAsync(Guid id)
    {
        var current = entries.First(q => q.Question.Id == id);

        var confirmed = string.IsNullOrEmpty(current.UsedInQuiz)
            ? await JS.ConfirmDeleteAsync(current.Question.Text)
            : await JS.ConfirmAsync(
                $"This question is planned in {current.UsedInQuiz}. Delete it and empty that slot?");
        if (!confirmed)
        {
            return;
        }

        await QuestionService.DeleteAsync(id);
        await MediaCleanupService.DeleteOrphanedAsync(current.Question.MediaFile);
        StateService.NotifyDataChanged();

        entries.RemoveAll(q => q.Question.Id == id);
        countByCategory = await QuestionService.GetCountByCategoryAsync();

        await ReloadAsync();
    }

    private string GetCategorySelectValue() => filterMode switch
    {
        CategoryFilter.Unusable => "unusable",

        CategoryFilter.Specific => filterCategoryId?.ToString() ?? "all",

        _ => "all"
    };

    private async Task OnCategoryChanged(ChangeEventArgs e)
    {
        var val = e.Value?.ToString();

        (filterMode, filterCategoryId) = val switch
        {
            "all" => (CategoryFilter.All, (Guid?)null),

            "unusable" => (CategoryFilter.Unusable, null),

            _ => Guid.TryParse(val, out var id)
                ? (CategoryFilter.Specific, id)
                : (CategoryFilter.All, null)
        };

        SetFilterState();
        await ReloadAsync();
    }

    private async Task OnPageChanged(int page)
    {
        currentPage = page;

        SetFilterState();
        await ReloadAsync();
    }

    private async Task ReloadAsync()
    {
        isLoading = true;

        StateHasChanged();
        await Task.Yield();

        var effectiveMode = (filterMode == CategoryFilter.All && showHidden)
            ? CategoryFilter.AllIncludingHidden
            : filterMode;

        (entries, totalCount) = await QuestionService.GetPagedAsync(
            page: currentPage,
            pageSize: Constants.PageSizeList,
            filterMode: effectiveMode,
            categoryId: filterCategoryId,
            showUsed: showUsed,
            tiebreaker: tiebreaker);

        isLoading = false;
    }

    private void SetFilterState()
    {
        StateService.QuestionsCategoryId = filterCategoryId;
        StateService.QuestionsFilterMode = filterMode;
        StateService.QuestionsPage = currentPage;
        StateService.QuestionsShowHidden = showHidden;
        StateService.QuestionsShowUsed = showUsed;
        StateService.QuestionsTiebreaker = tiebreaker;
    }

    private async Task ToggleReuseAsync(Guid id, bool value)
    {
        await QuestionService.UpdateReuseAsync(id, value);

        var index = entries.FindIndex(q => q.Question.Id == id);

        if (index >= 0)
        {
            var question = entries[index].Question;
            question.AllowReuse = value;
            entries[index].Question = question;
        }

        StateHasChanged();
    }

    #endregion Private Methods
}
