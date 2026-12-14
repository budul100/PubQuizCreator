using Microsoft.AspNetCore.Components;
using PubQuizCreator.Core.Models;
using PubQuizCreator.Core.Types;
using PubQuizCreator.Web.Helpers;
using PubQuizCreator.Web.Shared.Main;

namespace PubQuizCreator.Web.Pages.Quizzes;

public partial class Edit
{
    #region Private Fields

    private readonly HashSet<Guid> deselectedRoundIds = [];

    private int addSlotAfterPosition;
    private Guid? addSlotCategoryId;
    private Round? addSlotRound;
    private string[] availableTemplates = [];
    private Category[] categories = [];
    private Guid dragFromRound;
    private Guid dragFromSlot;
    private Guid dragFromSlotRound;
    private RoundSlot? editCategorySlot;
    private Guid? editCategorySlotCategoryId;
    private Question[] pickerAll = [];
    private Question[] pickerFiltered = [];
    private RoundSlot? pickerSlot;
    private TiebreakerFilter pickerTiebreaker = TiebreakerFilter.All;
    private HashSet<Guid> pickerTiebreakerIds = [];
    private Quiz? quiz;
    private UnidirectionalInput? searchInput;
    private string searchText = string.Empty;
    private Guid selectedTemplateId;
    private bool showTemplatePicker;
    private Template[] templates = [];

    #endregion Private Fields

    #region Public Properties

    [Parameter] public Guid Id { get; set; }

    #endregion Public Properties

    #region Private Properties

    // Convenience shorthand used in guards throughout this file
    private bool IsLocked => quiz?.IsCompleted == true;

    // All rounds with slots are selected unless the user has deselected them
    private Guid[] SelectedRoundIds => quiz?.Rounds
        .Where(r => r.Slots.Count > 0
            && !deselectedRoundIds.Contains(r.Id))
        .Select(r => r.Id).ToArray() ?? [];

    #endregion Private Properties

    #region Protected Methods

    protected override async Task OnInitializedAsync()
    {
        templates = await TemplateService.GetAllAsync();
        categories = await CategoryService.GetAllAsync();
        availableTemplates = SettingsService.GetPptxTemplateNames().ToArray();

        await ReloadAsync();
    }

    #endregion Protected Methods

    #region Private Methods

    private static bool IsInSelection(Round round, TiebreakerFilter filter) =>
        filter == TiebreakerFilter.All
        || round.IsTiebreaker == (filter == TiebreakerFilter.Only);

    private async Task AddEmptyRoundAsync()
    {
        if (IsLocked)
        {
            return;
        }

        await QuizService.AddEmptyRoundAsync(Id);
        await ReloadAsync();
    }

    private async Task AddRoundFromTemplateAsync()
    {
        if (IsLocked)
        {
            return;
        }

        await QuizService.AddRoundFromTemplateAsync(Id, selectedTemplateId);
        showTemplatePicker = false;
        selectedTemplateId = Guid.Empty;
        await ReloadAsync();
    }

    private void ApplyFilter()
    {
        pickerFiltered = pickerAll
            .Where(q => pickerTiebreaker == TiebreakerFilter.All
                || pickerTiebreakerIds.Contains(q.Id) == (pickerTiebreaker == TiebreakerFilter.Only))
            .Where(q => string.IsNullOrWhiteSpace(searchText)
                || q.Text.Contains(searchText, StringComparison.OrdinalIgnoreCase)
                || q.Answer.Contains(searchText, StringComparison.OrdinalIgnoreCase)).ToArray();
    }

    private async Task AssignAsync(Guid questionId)
    {
        if (IsLocked)
        {
            return;
        }

        if (pickerSlot == null)
        {
            return;
        }

        await QuizService.AssignQuestionAsync(pickerSlot.Id, questionId);

        pickerSlot = null;

        await ReloadAsync();
    }

    private async Task ConfirmAddSlotAsync()
    {
        if (IsLocked)
        {
            return;
        }

        if (addSlotRound == null)
        {
            return;
        }

        // Position 0 inserts above the first slot
        await QuizService.AddSlotToRoundAsync(
            roundId: addSlotRound.Id,
            categoryId: addSlotCategoryId,
            afterPosition: addSlotAfterPosition);

        addSlotRound = null;
        await ReloadAsync();
    }

    private async Task DropRound(Guid dropToId)
    {
        if (IsLocked)
        {
            return;
        }

        if (dragFromRound == Guid.Empty || dragFromRound == dropToId || quiz == null)
        {
            return;
        }

        var ordered = quiz.Rounds.OrderBy(r => r.Position).Select(r => r.Id).ToList();
        var fromIdx = ordered.IndexOf(dragFromRound);
        var toIdx = ordered.IndexOf(dropToId);
        ordered.RemoveAt(fromIdx);
        ordered.Insert(toIdx, dragFromRound);

        await QuizService.ReorderRoundsAsync(Id, ordered);
        dragFromRound = Guid.Empty;
        await ReloadAsync();
    }

    private async Task DropSlot(Guid roundId, Guid dropToSlotId)
    {
        if (IsLocked)
        {
            return;
        }

        if (dragFromSlot == Guid.Empty || dragFromSlot == dropToSlotId)
        {
            return;
        }

        if (dragFromSlotRound != roundId)
        {
            return;
        }

        var round = quiz!.Rounds.First(r => r.Id == roundId);
        var ordered = round.Slots.OrderBy(s => s.Position).Select(s => s.Id).ToList();
        var fromIdx = ordered.IndexOf(dragFromSlot);
        var toIdx = ordered.IndexOf(dropToSlotId);
        ordered.RemoveAt(fromIdx);
        ordered.Insert(toIdx, dragFromSlot);

        await QuizService.ReorderSlotsAsync(roundId, ordered);
        dragFromSlot = Guid.Empty;
        await ReloadAsync();
    }

    private void EditQuestion(Guid questionId)
    {
        Nav.NavigateTo($"/questions/{questionId}/edit?returnUrl=/quizzes/{Id}");
    }

    private bool IsSelectionActive(TiebreakerFilter filter)
    {
        var expected = quiz!.Rounds
            .Where(r => r.Slots.Count > 0
                && IsInSelection(
                    round: r,
                    filter: filter))
            .Select(r => r.Id).ToArray();

        return expected.Length > 0
            && expected.ToHashSet().SetEquals(SelectedRoundIds);
    }

    private void OpenAddSlot(Round round, int afterPosition)
    {
        if (IsLocked)
        {
            return;
        }

        addSlotRound = round;
        addSlotAfterPosition = afterPosition;
        addSlotCategoryId = null;
    }

    private async Task OpenPickerAsync(RoundSlot slot)
    {
        if (IsLocked)
        {
            return;
        }

        pickerSlot = slot;
        pickerAll = [];
        pickerFiltered = [];
        pickerTiebreaker = TiebreakerFilter.All;
        searchText = string.Empty;

        StateHasChanged();

        await Task.Yield();

        if (searchInput != null)
        {
            await searchInput.ClearAsync();
            await searchInput.FocusAsync();
        }

        pickerTiebreakerIds = [.. await QuestionService.GetTiebreakerIdsAsync()];
        pickerAll = await QuestionService.GetAvailableAsync(slot.CategoryId);

        ApplyFilter();
    }

    private async Task ReloadAsync()
    {
        quiz = await QuizService.GetDetailAsync(Id);
        AppState.SetPageTitle(quiz?.Title ?? "Quiz");
        AppState.NotifyDataChanged();

        if (quiz != null)
        {
            foreach (var round in quiz.Rounds)
            {
                if (AppState.RoundsKnown.Add(round.Id))
                {
                    AppState.RoundsCollapsed.Add(round.Id);
                }
            }
        }
    }

    private async Task RemoveRoundAsync(Guid roundId)
    {
        if (IsLocked)
        {
            return;
        }

        var round = quiz!.Rounds.First(r => r.Id == roundId);

        if (round.Slots.Count > 0)
        {
            ToastService.ShowError($"Round {round.Position} still has {round.Slots.Count} slot(s). Remove all slots first.");
            return;
        }

        var confirmed = await JS.ConfirmDeleteAsync($"Round {round.Position}");
        if (!confirmed)
        {
            return;
        }

        await QuizService.RemoveRoundAsync(roundId);
        deselectedRoundIds.Remove(roundId);
        await ReloadAsync();
    }

    private async Task RemoveSlotAsync(Guid slotId)
    {
        if (IsLocked)
        {
            return;
        }

        var confirmed = await JS.ConfirmDeleteAsync("this slot");
        if (!confirmed)
        {
            return;
        }

        await QuizService.RemoveSlotAsync(slotId);
        await ReloadAsync();
    }

    private async Task SaveCategoryAsync(Guid slotId)
    {
        if (IsLocked)
        {
            return;
        }

        await QuizService.AssignCategoryAsync(slotId, editCategorySlotCategoryId);
        editCategorySlot = null;

        await ReloadAsync();
    }

    private async Task SaveHeaderAsync()
    {
        if (IsLocked)
        {
            return;
        }

        if (quiz == null)
        {
            return;
        }

        await QuizService.UpdatePropsAsync(quiz.Id, quiz.Title, quiz.Date);
    }

    private async Task SaveRoundTiebreakerAsync(Round round, bool isTiebreaker)
    {
        if (IsLocked)
        {
            return;
        }

        round.IsTiebreaker = isTiebreaker;
        await QuizService.UpdateRoundTiebreakerAsync(
            roundId: round.Id,
            isTiebreaker: isTiebreaker);
    }

    private async Task SaveRoundTitleAsync(Round round, string? newTitle)
    {
        if (IsLocked)
        {
            return;
        }

        round.Title = newTitle;
        await QuizService.UpdateRoundTitleAsync(round.Id, newTitle);
    }

    private void SelectRounds(TiebreakerFilter filter)
    {
        foreach (var round in quiz!.Rounds)
        {
            if (IsInSelection(
                round: round,
                filter: filter))
            {
                deselectedRoundIds.Remove(round.Id);
            }
            else
            {
                deselectedRoundIds.Add(round.Id);
            }
        }
    }

    private void SetSearch(string text)
    {
        searchText = text;
        ApplyFilter();
    }

    // A new drag always clears the other kind, so a cancelled drag never takes effect later
    private void StartRoundDrag(Guid roundId)
    {
        if (IsLocked)
        {
            return;
        }

        dragFromRound = roundId;
        dragFromSlot = Guid.Empty;
    }

    private void StartSlotDrag(Guid roundId, Guid slotId)
    {
        if (IsLocked)
        {
            return;
        }

        dragFromRound = Guid.Empty;
        dragFromSlot = slotId;
        dragFromSlotRound = roundId;
    }

    private void ToggleAllCollapsed()
    {
        if (quiz == null)
        {
            return;
        }

        var allCollapsed = quiz.Rounds.All(r => AppState.RoundsCollapsed.Contains(r.Id));

        if (allCollapsed)
        {
            foreach (var r in quiz.Rounds)
            {
                AppState.RoundsCollapsed.Remove(r.Id);
            }
        }
        else
        {
            foreach (var r in quiz.Rounds)
            {
                AppState.RoundsCollapsed.Add(r.Id);
            }
        }
    }

    private void ToggleAllRounds()
    {
        if (quiz == null)
        {
            return;
        }

        var withSlots = quiz.Rounds
            .Where(r => r.Slots.Count > 0)
            .Select(r => r.Id)
            .ToHashSet();

        if (withSlots.IsSubsetOf(SelectedRoundIds))
        {
            deselectedRoundIds.UnionWith(withSlots);
        }
        else
        {
            deselectedRoundIds.ExceptWith(withSlots);
        }
    }

    private async Task ToggleCompletedAsync()
    {
        if (quiz == null)
        {
            return;
        }

        await QuizService.UpdateCompletedAsync(quiz.Id, !quiz.IsCompleted);
        quiz.IsCompleted = !quiz.IsCompleted;
        AppState.NotifyDataChanged();
    }

    private void ToggleRound(Guid roundId)
    {
        if (!AppState.RoundsCollapsed.Add(roundId))
        {
            AppState.RoundsCollapsed.Remove(roundId);
        }
    }

    private void ToggleRoundSelection(Guid roundId)
    {
        if (!deselectedRoundIds.Add(roundId))
        {
            deselectedRoundIds.Remove(roundId);
        }
    }

    private async Task UnassignAsync(Guid slotId)
    {
        if (IsLocked)
        {
            return;
        }

        await QuizService.AssignQuestionAsync(slotId, null);
        await ReloadAsync();
    }

    #endregion Private Methods
}
