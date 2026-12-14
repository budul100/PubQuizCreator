using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;
using PubQuizCreator.Core;
using PubQuizCreator.Core.Helpers;
using PubQuizCreator.Core.Models;
using PubQuizCreator.Core.Types;
using PubQuizCreator.Services.App;
using PubQuizCreator.Services.Content;
using PubQuizCreator.Web.Helpers;

namespace PubQuizCreator.Web.Pages.Questions;

public partial class Edit
{
    #region Private Fields

    private Category[] categories = [];
    private bool copiedToClipboard;
    private string? ideaText;
    private bool isInitialized;
    private string? originalMediaFile;
    private IBrowserFile? pendingFile;
    private Question question = new();
    private string? saveError;
    private bool saving;
    private int uploadKey;

    #endregion Private Fields

    #region Public Properties

    [Parameter] public Guid? Id { get; set; }

    [SupplyParameterFromQuery(Name = "ideaId")] public Guid? IdeaId { get; set; }

    [SupplyParameterFromQuery(Name = "categoryId")] public Guid? PreselectedCategoryId { get; set; }

    [SupplyParameterFromQuery(Name = "returnUrl")] public string? ReturnUrl { get; set; }

    #endregion Public Properties

    #region Private Properties

    private bool CanCheck => !string.IsNullOrWhiteSpace(question.Text)
        || !string.IsNullOrWhiteSpace(question.Answer);

    private bool CanSave => !string.IsNullOrWhiteSpace(question.Text)
        && question.CategoryId.HasValue
        && !string.IsNullOrWhiteSpace(question.Answer);

    private bool FromIdea => IdeaId.NullIfEmpty() != null;

    private bool IsNew => Id == null;

    [Inject] private MediaCleanupService MediaCleanupService { get; set; } = null!;

    [Inject] private ToastService ToastService { get; set; } = null!;

    #endregion Private Properties

    #region Protected Methods

    protected override async Task OnInitializedAsync()
    {
        var title = IsNew
            ? "New Question"
            : "Edit Question";

        StateService.SetPageTitle(title);

        categories = await CategoryService.GetAllAsync();

        if (!IsNew)
        {
            var q = await QuestionService.GetAsync(Id!.Value);

            if (q != null)
            {
                question.CategoryId = q.CategoryId;
                question.Text = q.Text;
                question.Answer = q.Answer;
                question.MediaFile = q.MediaFile;
                question.MediaType = q.MediaType;
                question.IsUnusable = q.IsUnusable;
                question.AllowReuse = q.AllowReuse;
                question.AnswerDescription = q.AnswerDescription;
                question.IsTimeSensitive = q.IsTimeSensitive;
                question.Description = q.Description;
                originalMediaFile = q.MediaFile;
            }
        }

        if (PreselectedCategoryId.NullIfEmpty() is { } catId)
        {
            question.CategoryId = catId;
        }

        await ApplyIdeaAsync();

        isInitialized = true;
    }

    protected override void OnParametersSet()
    {
        if (!isInitialized)
        {
            return;
        }

        if (PreselectedCategoryId.HasValue && PreselectedCategoryId != Guid.Empty)
        {
            question.CategoryId = PreselectedCategoryId.Value;
        }
    }

    #endregion Protected Methods

    #region Private Methods

    [GeneratedRegex(@"^(.+[!?])\s*(.+)$")] private static partial Regex RegexMatch();

    [GeneratedRegex(@"\s+")] private static partial Regex RegexNormalized();

    private async Task ApplyIdeaAsync()
    {
        if (IdeaId.NullIfEmpty() is not { } ideaId)
        {
            return;
        }

        var idea = await IdeaService.GetAsync(ideaId);
        if (idea == null)
        {
            return;
        }

        var normalized = RegexNormalized().Replace(idea.Text.Trim(), " ");
        var match = RegexMatch().Match(normalized);

        if (match.Success)
        {
            question.Text = match.Groups[1].Value.Trim();
            question.Answer = match.Groups[2].Value.Trim();
        }
        else
        {
            question.Text = normalized;
        }

        question.CategoryId = idea.CategoryId;
        question.IsTimeSensitive = idea.IsTimeSensitive;
        question.MediaFile = idea.MediaFile;
        question.MediaType = idea.MediaType;
        originalMediaFile = idea.MediaFile;
        ideaText = idea.Text;
    }

    // Marks the source idea as processed first, so its reference no longer keeps a replaced file alive
    private async Task CompleteMediaAsync()
    {
        if (IdeaId.NullIfEmpty() is { } ideaId)
        {
            await IdeaService.SetProcessedAsync(ideaId);
        }

        if (originalMediaFile != question.MediaFile)
        {
            await MediaCleanupService.DeleteOrphanedAsync(originalMediaFile);
        }

        originalMediaFile = question.MediaFile;
    }

    private async Task DeleteAndGoBackAsync()
    {
        var confirmed = await JS.ConfirmDeleteAsync(question.Text);
        if (!confirmed)
        {
            return;
        }

        saveError = null;

        try
        {
            if (Id.HasValue)
            {
                await QuestionService.DeleteAsync(Id.Value);
                await MediaCleanupService.DeleteOrphanedAsync(originalMediaFile);
            }

            Nav.NavigateTo(ReturnUrl ?? "/questions");
        }
        catch (InvalidOperationException ex)
        {
            saveError = ex.Message;
        }
    }

    private async Task DiscardIdeaAndGoBackAsync()
    {
        if (IdeaId.NullIfEmpty() is not { } ideaId)
        {
            Nav.NavigateTo("/ideas");
            return;
        }

        var confirmed = await JS.ConfirmAsync(
            "Discard this duplicate? The original idea will be deleted permanently.");
        if (!confirmed)
        {
            return;
        }

        var idea = await IdeaService.GetAsync(ideaId);
        if (idea != null)
        {
            await IdeaService.DeleteAsync(ideaId);
            await MediaCleanupService.DeleteOrphanedAsync(idea.MediaFile);
        }

        Nav.NavigateTo("/ideas");
    }

    private async Task MarkAsUnusableAsync()
    {
        var confirmed = await JS.ConfirmAsync(
            "Mark as unusable? The question will be saved and excluded from all lists, " +
            "but kept for duplicate detection.");
        if (!confirmed)
        {
            return;
        }

        saving = true;
        saveError = null;

        try
        {
            question.AllowReuse = false;
            question.IsUnusable = true;

            await PersistAsync();
            await CompleteMediaAsync();

            Nav.NavigateTo(FromIdea
                ? "/ideas"
                : ReturnUrl ?? "/questions");
        }
        catch (Exception ex)
        {
            question.IsUnusable = false;
            saveError = $"Error: {ex.Message}";
        }
        finally
        {
            saving = false;
        }
    }

    private async Task MarkAsUsableAsync()
    {
        question.IsUnusable = false;
        question.AllowReuse = false;

        await Task.CompletedTask;
        StateHasChanged();
    }

    private void OnCategoryChanged(ChangeEventArgs e)
    {
        if (Guid.TryParse(
            input: e.Value?.ToString(),
            result: out var id))
        {
            question.CategoryId = id.NullIfEmpty();
        }
        else
        {
            question.CategoryId = default;
        }
    }

    private void OnFileChanged((IBrowserFile File, MediaType Type) args)
    {
        pendingFile = args.File;
        question.MediaType = args.Type;
    }

    private async Task OpenAiPromptAsync()
    {
        var template = Configuration["Quiz:PromptTemplate"]
            ?? "Category: {category}\nQuestion: {question}\nAnswer: {answer}";

        var categoryName = categories
            .FirstOrDefault(c => c.Id == question.CategoryId)?.Name ?? "—";

        var prompt = template
            .Replace("{category}", categoryName)
            .Replace("{question}", question.Text)
            .Replace("{answer}", question.Answer);

        await JS.InvokeVoidAsync("navigator.clipboard.writeText", prompt);

        var aiUrl = Configuration["Quiz:AiUrl"];
        if (!string.IsNullOrWhiteSpace(aiUrl))
        {
            await JS.InvokeVoidAsync("open", aiUrl, "_blank");
        }

        // User feedback: toast and button text
        ToastService.ShowSuccess("Prompt copied to clipboard!");
        copiedToClipboard = true;

        _ = Task.Delay(2500).ContinueWith(_ =>
        {
            copiedToClipboard = false;
            InvokeAsync(StateHasChanged);
        });
    }

    private async Task PersistAsync()
    {
        var previousFile = question.MediaFile;
        var uploadedFile = default(string);

        try
        {
            // Upload pending file to disk before persisting metadata
            if (pendingFile != null)
            {
                await using var stream = pendingFile.OpenReadStream(
                    maxAllowedSize: Constants.MaxUploadSizeBytes);

                uploadedFile = await MediaService.SaveAsync(
                    stream: stream,
                    fileName: pendingFile.Name);

                question.MediaFile = uploadedFile;
            }

            question.Id = Id ?? Guid.NewGuid();

            if (IsNew)
            {
                await QuestionService.CreateAsync(question);
            }
            else
            {
                await QuestionService.UpdateAsync(question);
            }
        }
        catch
        {
            MediaService.Delete(uploadedFile);
            question.MediaFile = previousFile;
            throw;
        }

        pendingFile = null;
        uploadKey++;
    }

    // The file itself is deleted on save only, so "Cancel" keeps it
    private void RemoveMedia()
    {
        question.MediaFile = null;
        question.MediaType = MediaType.None;
        pendingFile = null;
        uploadKey++;
    }

    private async Task SaveAsync()
    {
        if (!CanSave)
        {
            return;
        }

        saving = true;
        saveError = null;

        try
        {
            await PersistAsync();
            await CompleteMediaAsync();

            StateService.NotifyDataChanged();

            var nextCategoryId = question.CategoryId;

            if (FromIdea)
            {
                Nav.NavigateTo("/ideas");
            }
            else if (IsNew)
            {
                // Stay on new form, carry category selection over
                question = new Question
                {
                    CategoryId = nextCategoryId
                };
                originalMediaFile = null;

                var query = nextCategoryId.HasValue ? $"?categoryId={nextCategoryId}" : "";
                Nav.NavigateTo($"/questions/new{query}");
            }
            else
            {
                Nav.NavigateTo(ReturnUrl ?? "/questions");
            }
        }
        catch (Exception ex)
        {
            saveError = $"Error: {ex.Message}";
        }
        finally
        {
            saving = false;
        }
    }

    private void SetAnswer(string text)
    {
        question.Answer = text;
    }

    private void SetAnswerDescription(string text)
    {
        question.AnswerDescription = text;
    }

    private void SetTextLong(string text)
    {
        question.Description = text;
    }

    private void SetTextShort(string text)
    {
        question.Text = text;
    }

    #endregion Private Methods
}
