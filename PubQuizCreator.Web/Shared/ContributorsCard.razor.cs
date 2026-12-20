using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;
using PubQuizCreator.Core.Models;
using PubQuizCreator.Web.Helpers;

namespace PubQuizCreator.Web.Shared;

public partial class ContributorsCard
{
    #region Private Fields

    private Contributor[] contributors = [];
    private string? inviteLink;
    private string? inviteName;
    private string newName = "";

    #endregion Private Fields

    #region Protected Methods

    protected override async Task OnInitializedAsync()
    {
        contributors = await ContributorService.GetAllAsync();
    }

    #endregion Protected Methods

    #region Private Methods

    private async Task AddAsync()
    {
        if (string.IsNullOrWhiteSpace(newName))
        {
            return;
        }

        try
        {
            var name = newName.Trim();
            var token = await ContributorService.CreateAsync(name);

            newName = "";
            await ShowInviteAsync(
                name: name,
                token: token);
        }
        catch (Exception ex)
        {
            ToastService.ShowError($"Error: {ex.Message}");
        }
    }

    private async Task CopyAsync()
    {
        try
        {
            await JS.InvokeVoidAsync("navigator.clipboard.writeText", inviteLink);
            ToastService.ShowSuccess("Link copied.");
        }
        catch (JSException)
        {
            ToastService.ShowError("Copy failed, select the link manually.");
        }
    }

    private async Task DeleteAsync(Contributor contributor)
    {
        var confirmed = await JS.ConfirmDeleteAsync(contributor.Name);
        if (!confirmed)
        {
            return;
        }

        await ContributorService.DeleteAsync(contributor.Id);

        inviteLink = null;
        contributors = await ContributorService.GetAllAsync();
    }

    private async Task OnKeyDownAsync(KeyboardEventArgs e)
    {
        if (e.Key == "Enter")
        {
            await AddAsync();
        }
    }

    private async Task RenewAsync(Contributor contributor)
    {
        var confirmed = await JS.ConfirmAsync($"Create a new link for {contributor.Name}? The old link stops working.");
        if (!confirmed)
        {
            return;
        }

        var token = await ContributorService.RenewAsync(contributor.Id);

        await ShowInviteAsync(
            name: contributor.Name,
            token: token);
    }

    private async Task ShowInviteAsync(string name, string token)
    {
        inviteName = name;
        inviteLink = Nav.ToAbsoluteUri($"/invite/{token}").ToString();
        contributors = await ContributorService.GetAllAsync();
    }

    #endregion Private Methods
}
