namespace PubQuizCreator.Core;

public static class Constants
{
    #region Public Fields

    // Name of the application, used for the browser tab title
    public const string AppName = "Pub Quiz Creator";

    // Similarities based on L2 distance with mxbai-embed-large (1024 dimensions).
    // Range is roughly 0.0 (identical) to ~1.1 (unrelated).
    public const string AutoOpenGetter = "getAutoOpenCapture";
    public const string AutoOpenSetter = "setAutoOpenCapture";

    // Default Ollama embedding model. Can be overridden via appsettings.json (Ollama:EmbeddingModel).
    public const string EmbeddingDefaultModel = "mxbai-embed-large";

    // Number of dimensions for the embedding model. Must match the model used in Ollama and the database column type.
    public const int EmbeddingDimensions = 1024;

    // Number of embeddings saved to the database in a single batch during re-embedding.
    public const int EmbeddingReEmbedSize = 50;

    // Default font size if not defined in app settings.
    public const float FontSizeDefault = 8f;

    // Header font size if not defined in app settings.
    public const float FontSizeHeader = 11f;

    // Debounce time in milliseconds for the search input to avoid excessive API calls.
    public const int InputDebounceTime = 800;

    // Maximum size of a single SignalR message (1 MB). Uploads are streamed in smaller chunks.
    public const long MaxHubMessageSizeBytes = 1024 * 1024;

    // Maximum allowed file size for uploads (200 MB).
    public const long MaxUploadSizeBytes = 200 * 1024 * 1024;

    // Timeout for Ollama embedding requests (model may need a moment to load).
    public const int OllamaEmbeddingTimeoutSeconds = 10;

    // Timeout for Ollama health checks.
    public const int OllamaHealthTimeoutSeconds = 3;

    // Interval for polling Ollama availability in the top bar (seconds).
    public const int OllamaStatusPollIntervalSeconds = 30;

    // Number of elements shown in list views.
    public const int PageSizeList = 50;

    // Number of elements shown in list views.
    public const int PageSizePicker = 20;

    // Number of hits per group on the search page, before "Show all" is used.
    public const int SearchPreviewSize = 20;

    // Upper limit of hits per group on the search page.
    public const int SearchSizeMax = 500;

    // Semantic search: maximum distance and number of hits. Queries are short, so this is wider than for duplicates.
    public const double SemanticDistanceMax = 1.0;

    public const int SemanticHitCount = 8;

    // Minimum length for meaningful vector search (at least x haracters in the question or answer)
    public const int SimilaritySearchLengthMin = 10;

    // Similarity thresholds for "very similar" — likely duplicate
    public const double SimilarityThresholdHigh = 0.55;

    // Similarity thresholds for "similar" — worth checking
    public const double SimilarityThresholdMedium = 0.70;

    // Default name of the answer shape. Can be overridden in the settings.
    public const string TemplateShapeAnswer = "Answer";

    // Default name of the optional answer note shape. Can be overridden in the settings.
    public const string TemplateShapeAnswerDescription = "AnswerDescription";

    // Default name of the audio shape, which holds the sound and its animation in the template. Can be overridden in the settings.
    public const string TemplateShapeAudio = "Audio";

    // Default name of the image shape. Can be overridden in the settings.
    public const string TemplateShapeImage = "Image";

    // Default name of the question shape. Can be overridden in the settings.
    public const string TemplateShapeQuestion = "Question";

    // Default name of the optional question note shape. Can be overridden in the settings.
    public const string TemplateShapeQuestionDescription = "QuestionDescription";

    // Default name of the title shape. Can be overridden in the settings.
    public const string TemplateShapeTitle = "Title";

    // Default name of the video shape, which holds the clip and its animation in the template. Can be overridden in the settings.
    public const string TemplateShapeVideo = "Video";

    // Default name of the answer template slide. Can be overridden in the settings.
    public const string TemplateSlideAnswer = "Answer";

    // Default name of the audio template slide. Can be overridden in the settings.
    public const string TemplateSlideAudio = "Audio";

    // Default name of the image template slide. Can be overridden in the settings.
    public const string TemplateSlideImage = "Image";

    // Default name of the question template slide. Can be overridden in the settings.
    public const string TemplateSlideQuestion = "Question";

    // Default name of the video template slide. Can be overridden in the settings.
    public const string TemplateSlideVideo = "Video";

    // Maximum recommended character length for the short question text (used in presentation).
    public const int TextShortWarnLength = 100;

    #endregion Public Fields
}
