using PubQuizCreator.Core.Models;
using PubQuizCreator.Web.Helpers;

namespace PubQuizCreator.Web.Pages.Quizzes;

public partial class Index
{
    #region Private Fields

    private const string NewTitle = "New Quiz";

    private bool isLoading = true;
    private DateOnly newDate = DateOnly.FromDateTime(DateTime.Today);
    private QuizSummary[] quizzes = [];
    private bool showCreate;

    #endregion Private Fields

    #region Protected Methods

    protected override async Task OnInitializedAsync()
    {
        StateService.SetPageTitle("Quizzes");
        await ReloadAsync();
    }

    #endregion Protected Methods

    #region Private Methods

    private async Task CreateAsync()
    {
        var quiz = await QuizService.CreateAsync(
            title: NewTitle,
            date: newDate);

        Nav.NavigateTo($"/quizzes/{quiz.Id}");
    }

    private async Task DeleteAsync(QuizSummary quiz)
    {
        var confirmed = await JS.ConfirmDeleteAsync(quiz.Title);
        if (!confirmed)
        {
            return;
        }

        await QuizService.DeleteAsync(quiz.Id);
        StateService.NotifyDataChanged();
        await ReloadAsync();
    }

    private async Task ReloadAsync()
    {
        isLoading = true;

        quizzes = await QuizService.GetSummariesAsync(StateService.QuizzesActiveOnly);

        isLoading = false;
    }

    #endregion Private Methods
}
