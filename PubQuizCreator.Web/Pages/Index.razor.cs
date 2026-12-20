using Microsoft.JSInterop;
using PubQuizCreator.Core.Models;

namespace PubQuizCreator.Web.Pages;

public partial class Index
{
    #region Private Fields

    private Tally[]? ideas;
    private int ideasUnassigned;
    private bool isLoaded;
    private int nextOpen;
    private Quiz? nextQuiz;
    private Tally[]? nextTallies;
    private int nextTiebreakerOpen;
    private int nextTiebreakerTotal;
    private int nextTotal;
    private Tally[]? questions;

    #endregion Private Fields

    #region Protected Methods

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender)
        {
            return;
        }

        var isInternal = await JS.InvokeAsync<bool>("consumeInternalNavigation");
        if (isInternal)
        {
            return;
        }

        var autoOpen = await JS.InvokeAsync<bool>("getAutoOpenCapture");
        if (autoOpen)
        {
            Nav.NavigateTo("/ideas/new");
        }
    }

    protected override async Task OnInitializedAsync()
    {
        StateService.SetPageTitle("Dashboard");

        ideas = await IdeaService.GetTalliesAsync();
        ideasUnassigned = ideas.FirstOrDefault(t => t.Category == null)?.Count ?? 0;

        questions = await QuestionService.GetTalliesOpenAsync();
        nextQuiz = await QuizService.GetNextAsync();

        if (nextQuiz != default)
        {
            var slots = nextQuiz.Rounds.SelectMany(r => r.Slots).ToArray();
            var questionSlots = slots.Where(s => !s.IsTiebreaker).ToArray();
            var tiebreakerSlots = slots.Where(s => s.IsTiebreaker).ToArray();

            nextTotal = questionSlots.Length;
            nextOpen = questionSlots.Count(s => s.QuestionId == null);
            nextTiebreakerTotal = tiebreakerSlots.Length;
            nextTiebreakerOpen = tiebreakerSlots.Count(s => s.QuestionId == null);

            nextTallies = questionSlots
                .GroupBy(s => s.Category)
                .Select(g => new Tally(
                    category: g.Key,
                    count: g.Count(s => s.QuestionId == null)))
                .OrderBy(x => x.Category?.Name)
                .ToArray();
        }

        isLoaded = true;
    }

    #endregion Protected Methods

    #region Private Methods

    private void OpenNextQuiz()
    {
        if (nextQuiz != null)
        {
            Nav.NavigateTo($"/quizzes/{nextQuiz.Id}");
        }
    }

    #endregion Private Methods
}
