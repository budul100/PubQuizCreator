using System.Security.Claims;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Forms;
using PubQuizCreator.Core;
using PubQuizCreator.Core.Helpers;
using PubQuizCreator.Core.Models;
using PubQuizCreator.Core.Types;
using PubQuizCreator.Services.Content;
using PubQuizCreator.Web.Helpers;

namespace PubQuizCreator.Web.Pages.Ideas;

public partial class New
{
    #region Private Fields

    private Category[] categories = [];
    private Guid categoryId;
    private Guid? contributorId;
    private bool isContributor;
    private bool isTimeSensitive;
    private MediaType mediaType = MediaType.None;
    private IBrowserFile? pendingFile;
    private bool saved;
    private string? saveError;
    private bool saving;
    private string text = "";
    private int uploadKey;

    #endregion Private Fields

    #region Private Properties

    [Inject] private AuthenticationStateProvider AuthState { get; set; } = null!;

    [Inject] private MediaService MediaService { get; set; } = null!;

    #endregion Private Properties

    #region Protected Methods

    protected override async Task OnInitializedAsync()
    {
        AppState.SetPageTitle("Capture Idea");

        var state = await AuthState.GetAuthenticationStateAsync();
        isContributor = state.User.IsInRole(AuthNames.RoleContributor);
        if (isContributor
            && Guid.TryParse(state.User.FindFirstValue(ClaimTypes.NameIdentifier), out var parsedId))
        {
            contributorId = parsedId;
        }

        categories = (await CategoryService.GetAllAsync()).Where(c => !c.IsHidden).ToArray();
    }

    #endregion Protected Methods

    #region Private Methods

    private void OnFileChanged((IBrowserFile File, MediaType Type) args)
    {
        pendingFile = args.File;
        mediaType = args.Type;
    }

    private void RemoveMedia()
    {
        mediaType = MediaType.None;
        pendingFile = null;
        uploadKey++;
    }

    private async Task SaveAsync()
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        saving = true;
        saved = false;
        saveError = null;

        var mediaFile = default(string);

        try
        {
            if (pendingFile != null)
            {
                await using var stream = pendingFile.OpenReadStream(
                    maxAllowedSize: Constants.MaxUploadSizeBytes);

                mediaFile = await MediaService.SaveAsync(
                    stream: stream,
                    fileName: pendingFile.Name);
            }

            await IdeaService.CreateAsync(
                text: text.Trim(),
                categoryId: categoryId.NullIfEmpty(),
                isTimeSensitive: isTimeSensitive,
                mediaFile: mediaFile,
                mediaType: mediaFile == null
                    ? MediaType.None
                    : mediaType,
                contributorId: contributorId);

            text = "";
            categoryId = Guid.Empty;
            isTimeSensitive = false;
            RemoveMedia();
            saved = true;
        }
        catch (Exception ex)
        {
            MediaService.Delete(mediaFile);
            saveError = $"Error: {ex.Message}";
        }
        finally
        {
            saving = false;
        }
    }

    #endregion Private Methods
}
