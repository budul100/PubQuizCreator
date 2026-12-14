using Microsoft.AspNetCore.Components;
using PubQuizCreator.Core;
using PubQuizCreator.Core.Helpers;
using PubQuizCreator.Core.Models;
using PubQuizCreator.Core.Types;
using PubQuizCreator.Web.Helpers;

namespace PubQuizCreator.Web.Pages.Ideas;

public partial class Index
{
    #region Private Fields

    private Category[] categories = [];
    private int currentPage = 1;
    private Idea[] entries = [];
    private Guid? filterCategoryId;
    private Idea[] filtered = [];
    private IdeaFilter filterMode = IdeaFilter.All;
    private bool isLoading = true;
    private (Guid IdeaId, Guid? OldCategoryId)? lastAssignment;
    private bool onlyTimeSensitive;
    private Idea[] paged = [];
    private IdeaSort sort = IdeaSort.Newest;
    private Timer? undoTimer;

    #endregion Private Fields

    #region Public Properties

    [SupplyParameterFromQuery(Name = "categoryId")]
    public Guid? InitialCategoryId { get; set; }

    [SupplyParameterFromQuery(Name = "uncategorized")]
    public bool InitialUncategorized { get; set; }

    #endregion Public Properties

    #region Private Properties

    private Category? SelectedCategory => filterMode == IdeaFilter.Specific
        ? categories.FirstOrDefault(c => c.Id == filterCategoryId)
        : null;

    #endregion Private Properties

    #region Public Methods

    public void Dispose()
    {
        undoTimer?.Dispose();

        GC.SuppressFinalize(this);
    }

    #endregion Public Methods

    #region Protected Methods

    protected override async Task OnInitializedAsync()
    {
        StateService.SetPageTitle("Ideas");

        onlyTimeSensitive = StateService.IdeasOnlyTimeSensitive;
        sort = StateService.IdeasSort;

        if (InitialUncategorized)
        {
            filterMode = IdeaFilter.Uncategorized;
        }
        else if (InitialCategoryId.HasValue
            && InitialCategoryId != Guid.Empty)
        {
            filterMode = IdeaFilter.Specific;
            filterCategoryId = InitialCategoryId.Value;
        }
        else
        {
            var savedId = StateService.IdeasSelectedCategory;
            if (savedId != Guid.Empty)
            {
                filterMode = IdeaFilter.Specific;
                filterCategoryId = savedId;
            }
        }

        categories = (await CategoryService.GetAllAsync())
            .Where(c => !c.IsHidden).ToArray();
        await ReloadAsync();

        if (filterMode == IdeaFilter.All
            && entries.Any(i => i.CategoryId == null))
        {
            filterMode = IdeaFilter.Uncategorized;
        }

        ApplyFilter();
    }

    #endregion Protected Methods

    #region Private Methods

    private void ApplyFilter()
    {
        SaveFilterState();

        var currents = entries
            .Where(i => filterMode switch
            {
                IdeaFilter.Uncategorized => i.CategoryId == null,
                IdeaFilter.Specific => i.CategoryId == filterCategoryId,
                _ => true
            })
            .Where(i => !onlyTimeSensitive || i.IsTimeSensitive);

        filtered = Sort(currents);

        currentPage = 1;
        ApplyPaging();
    }

    private void ApplyPaging()
    {
        paged = filtered
            .Skip((currentPage - 1) * Constants.PageSizeList)
            .Take(Constants.PageSizeList).ToArray();
    }

    private async Task AssignCategoryAsync(Guid ideaId, string? categoryIdStr)
    {
        if (!Guid.TryParse(categoryIdStr, out var categoryId))
        {
            return;
        }

        var idea = entries.First(i => i.Id == ideaId);
        lastAssignment = (ideaId, idea.CategoryId);

        await IdeaService.UpdateCategoryAsync(ideaId, categoryId.NullIfEmpty());

        idea.CategoryId = categoryId;
        idea.Category = categories.First(c => c.Id == categoryId);

        ApplyFilter();

        undoTimer?.Dispose();
        undoTimer = new Timer(async _ =>
        {
            lastAssignment = null;
            await InvokeAsync(StateHasChanged);
        }, null, 5000, Timeout.Infinite);
    }

    private async Task DeleteAsync(Guid id)
    {
        var current = entries.First(i => i.Id == id);

        var confirmed = await JS.ConfirmDeleteAsync(current.Text);
        if (!confirmed)
        {
            return;
        }

        await IdeaService.DeleteAsync(id);
        await MediaCleanupService.DeleteOrphanedAsync(current.MediaFile);

        await ReloadAsync();
    }

    private string GetCategorySelectValue() => filterMode switch
    {
        IdeaFilter.Uncategorized => "uncategorized",
        IdeaFilter.Specific => filterCategoryId?.ToString() ?? "all",
        _ => "all"
    };

    private string GetSortClass(IdeaSort value) => sort == value
        ? "active"
        : "";

    private void OnCategoryChanged(ChangeEventArgs e)
    {
        var val = e.Value?.ToString();
        (filterMode, filterCategoryId) = val switch
        {
            "all" => (IdeaFilter.All, (Guid?)null),

            "uncategorized" => (IdeaFilter.Uncategorized, null),

            _ => Guid.TryParse(val, out var id)
                ? (IdeaFilter.Specific, id)
                : (IdeaFilter.All, null)
        };
        ApplyFilter();
    }

    private void OnCoverageFilterAsync(Guid categoryId)
    {
        filterMode = IdeaFilter.Specific;
        filterCategoryId = categoryId;
        ApplyFilter();
    }

    private void OnPageChanged(int page)
    {
        currentPage = page;
        ApplyPaging();
        StateHasChanged();
    }

    private async Task ReloadAsync()
    {
        isLoading = true;

        entries = await IdeaService.GetOpenAsync();

        isLoading = false;

        ApplyFilter();
        StateHasChanged();
    }

    private void SaveFilterState()
    {
        StateService.IdeasOnlyTimeSensitive = onlyTimeSensitive;
        StateService.IdeasSort = sort;
        StateService.IdeasSelectedCategory = filterMode == IdeaFilter.Specific
            ? filterCategoryId ?? Guid.Empty
            : Guid.Empty;
    }

    private void SetSort(IdeaSort value)
    {
        sort = value;

        // A new seed only on request, so the list does not jump while ideas are edited
        if (value == IdeaSort.Random)
        {
            StateService.IdeasShuffleSeed = Random.Shared.Next();
        }

        ApplyFilter();
    }

    // Time-sensitive ideas stay on top in every sort order
    private Idea[] Sort(IEnumerable<Idea> ideas)
    {
        var urgentFirst = ideas.OrderByDescending(i => i.IsTimeSensitive);

        var result = sort switch
        {
            IdeaSort.Oldest => urgentFirst.ThenBy(i => i.CreatedAt),
            IdeaSort.Random => urgentFirst.ThenBy(i => HashCode.Combine(i.Id, StateService.IdeasShuffleSeed)),
            _ => urgentFirst.ThenByDescending(i => i.CreatedAt)
        };

        return result.ToArray();
    }

    private async Task ToggleTimeSensitiveAsync(Guid id, bool value)
    {
        await IdeaService.UpdateTimeSensitiveAsync(id, value);

        var idea = entries.First(i => i.Id == id);
        idea.IsTimeSensitive = value;

        ApplyFilter();
    }

    private async Task UndoAssignAsync()
    {
        if (lastAssignment == null)
        {
            return;
        }

        var (ideaId, oldCategoryId) = lastAssignment.Value;

        await IdeaService.UpdateCategoryAsync(ideaId, oldCategoryId);

        var idea = entries.First(i => i.Id == ideaId);
        idea.CategoryId = oldCategoryId;
        idea.Category = oldCategoryId == null ? null : categories.FirstOrDefault(c => c.Id == oldCategoryId);

        lastAssignment = null;
        undoTimer?.Dispose();

        ApplyFilter();
    }

    #endregion Private Methods
}
