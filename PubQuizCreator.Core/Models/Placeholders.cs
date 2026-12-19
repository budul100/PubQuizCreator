using static PubQuizCreator.Core.Constants;

namespace PubQuizCreator.Core.Models;

// Names of the template slides and shapes, which the PPTX export looks for in a template
public class Placeholders
{
    #region Public Properties

    public string ShapeAnswer { get; set; } = TemplateShapeAnswer;

    public string ShapeAnswerDescription { get; set; } = TemplateShapeAnswerDescription;

    public string ShapeAudio { get; set; } = TemplateShapeAudio;

    public string ShapeMedia { get; set; } = TemplateShapeMedia;

    public string ShapeQuestion { get; set; } = TemplateShapeQuestion;

    public string ShapeQuestionDescription { get; set; } = TemplateShapeQuestionDescription;

    public string ShapeTitle { get; set; } = TemplateShapeTitle;

    public string ShapeVideo { get; set; } = TemplateShapeVideo;

    public string SlideAnswer { get; set; } = TemplateSlideAnswer;

    public string SlideAudio { get; set; } = TemplateSlideAudio;

    public string SlideMedia { get; set; } = TemplateSlideMedia;

    public string SlideQuestion { get; set; } = TemplateSlideQuestion;

    #endregion Public Properties
}
