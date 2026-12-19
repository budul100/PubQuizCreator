using static PubQuizCreator.Core.Constants;

namespace PubQuizCreator.Core.Models;

// Names of the template slides and shapes, which the PPTX export looks for in a template
public class Placeholders
{
    #region Public Properties

    public string ShapeAnswer { get; set; } = TemplateShapeAnswer;

    public string ShapeAnswerDescription { get; set; } = TemplateShapeAnswerDescription;

    public string ShapeAudio { get; set; } = TemplateShapeAudio;

    public string ShapeImage { get; set; } = TemplateShapeImage;

    public string ShapeQuestion { get; set; } = TemplateShapeQuestion;

    public string ShapeQuestionDescription { get; set; } = TemplateShapeQuestionDescription;

    public string ShapeTitle { get; set; } = TemplateShapeTitle;

    public string ShapeVideo { get; set; } = TemplateShapeVideo;

    public string SlideAnswer { get; set; } = TemplateSlideAnswer;

    public string SlideAudio { get; set; } = TemplateSlideAudio;

    public string SlideImage { get; set; } = TemplateSlideImage;

    public string SlideQuestion { get; set; } = TemplateSlideQuestion;

    public string SlideVideo { get; set; } = TemplateSlideVideo;

    #endregion Public Properties
}
