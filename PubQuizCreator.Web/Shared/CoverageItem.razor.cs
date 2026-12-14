using Microsoft.AspNetCore.Components;
using PubQuizCreator.Core.Models;
using PubQuizCreator.Core.Types;
using PubQuizCreator.Web.Helpers;

namespace PubQuizCreator.Web.Shared;

public partial class CoverageItem
{
    #region Public Properties

    [Parameter, EditorRequired] public Coverage Item { get; set; } = null!;

    [Parameter] public CoverageMode Mode { get; set; }

    [Parameter] public bool NavigateToQuestions { get; set; }

    [Parameter] public EventCallback<Guid> OnCategorySelected { get; set; }

    #endregion Public Properties

    #region Private Properties

    private static string BadgeClass => "badge d-flex align-items-center justify-content-between gap-2 w-100";

    private string BadgeStyle
    {
        get
        {
            var color = Item.Category.ColorHex;
            var opacity = Item.IsCoveredQuestions
                ? " opacity: 0.35;"
                : "";

            return $"background-color: {color}; color: {color.TextColor()};{opacity}";
        }
    }

    private string CountClass => Item.IsCoveredQuestions
        ? "fw-normal text-nowrap"
        : "fw-bold text-nowrap";

    private string CountContent => Item.IsCoveredQuestions
        ? $"{Item.QuestionsAvailable}/{Item.SlotsOpen} ✓"
        : $"{Item.QuestionsAvailable}/{Item.SlotsOpen} (−{Item.QuestionsOpen})";

    #endregion Private Properties
}
