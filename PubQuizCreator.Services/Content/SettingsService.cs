using System.Text.Json;
using Microsoft.Extensions.Configuration;
using PubQuizCreator.Core;
using PubQuizCreator.Core.Models;

namespace PubQuizCreator.Services.Content;

public class SettingsService(IConfiguration configuration)
{
    #region Private Fields

    private static readonly JsonSerializerOptions jsonOptions = new()
    {
        WriteIndented = true
    };

    private static readonly HashSet<string> templateExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".potx", ".pptx"
    };

    private readonly string overridePath = GetPathOverride(configuration);

    #endregion Private Fields

    #region Public Methods

    public static string GetPathOverride(IConfiguration configuration)
    {
        var result = configuration["App:SettingsOverridePath"];

        if (string.IsNullOrWhiteSpace(result))
        {
            return Path.Combine(AppContext.BaseDirectory, "settings.override.json");
        }

        if (!Path.IsPathRooted(result))
        {
            result = Path.Combine(AppContext.BaseDirectory, result);
        }

        return result;
    }

    public string GetFormatTitle() => configuration["Export:TitleFormat"]
        ?? "Question {position}";

    public string GetPathMedia() => GetFolder("Media:StoragePath");

    public string GetPathTemplates() => GetFolder("Export:TemplatesPath");

    public Placeholders GetPlaceholders()
    {
        var configured = configuration
            .GetSection("Export:Placeholders")
            .Get<Placeholders>() ?? new();

        // Blank entries fall back to the defaults, so a cleared field can never break the export
        return new()
        {
            ShapeAnswer = OrDefault(configured.ShapeAnswer, Constants.TemplateShapeAnswer),
            ShapeAnswerDescription = OrDefault(configured.ShapeAnswerDescription, Constants.TemplateShapeAnswerDescription),
            ShapeAudio = OrDefault(configured.ShapeAudio, Constants.TemplateShapeAudio),
            ShapeImage = OrDefault(configured.ShapeImage, Constants.TemplateShapeImage),
            ShapeQuestion = OrDefault(configured.ShapeQuestion, Constants.TemplateShapeQuestion),
            ShapeQuestionDescription = OrDefault(configured.ShapeQuestionDescription, Constants.TemplateShapeQuestionDescription),
            ShapeTitle = OrDefault(configured.ShapeTitle, Constants.TemplateShapeTitle),
            ShapeVideo = OrDefault(configured.ShapeVideo, Constants.TemplateShapeVideo),
            SlideAnswer = OrDefault(configured.SlideAnswer, Constants.TemplateSlideAnswer),
            SlideAudio = OrDefault(configured.SlideAudio, Constants.TemplateSlideAudio),
            SlideImage = OrDefault(configured.SlideImage, Constants.TemplateSlideImage),
            SlideQuestion = OrDefault(configured.SlideQuestion, Constants.TemplateSlideQuestion),
            SlideVideo = OrDefault(configured.SlideVideo, Constants.TemplateSlideVideo)
        };
    }

    public IEnumerable<string> GetPptxTemplateNames()
    {
        return configuration
            .GetSection("Export:PptxTemplates")
            .Get<string[]>()
            ?.Where(f => !string.IsNullOrWhiteSpace(f))
            ?? [];
    }

    public string? GetPptxTemplatePath(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return null;
        }

        // Only the file name counts, so a template can never point outside the templates folder
        var path = Path.Combine(GetPathTemplates(), Path.GetFileName(fileName));

        return File.Exists(path) ? path : null;
    }

    public Settings Read()
    {
        return new()
        {
            AiPrompt = configuration["Quiz:PromptTemplate"] ?? "",
            AiUrl = configuration["Quiz:AiUrl"] ?? "",
            PrintFontSizeDefault = configuration.GetValue("Print:FontSizeDefault", 8f),
            PrintFontSizeHeader = configuration.GetValue("Print:FontSizeHeader", 11f),
            Placeholders = GetPlaceholders(),
            PptxTemplates = GetPptxTemplateNames().ToList(),
            TextShortWarnLength = configuration.GetValue("Quiz:TextShortWarnLength", Constants.TextShortWarnLength),
            TitleFormat = configuration["Export:TitleFormat"] ?? "Question {position}"
        };
    }

    public async Task SaveAsync(Settings settings, CancellationToken ct = default)
    {
        var data = new
        {
            Export = new
            {
                settings.TitleFormat,
                settings.PptxTemplates,
                settings.Placeholders
            },

            Quiz = new
            {
                PromptTemplate = settings.AiPrompt,
                settings.AiUrl,
                settings.TextShortWarnLength
            },

            Print = new
            {
                FontSizeDefault = settings.PrintFontSizeDefault,
                FontSizeHeader = settings.PrintFontSizeHeader
            }
        };

        var json = JsonSerializer.Serialize(data, jsonOptions);
        await File.WriteAllTextAsync(overridePath, json, ct);

        // Reload configuration so in-memory values reflect the saved state
        if (configuration is IConfigurationRoot root)
        {
            root.Reload();
        }
    }

    public async Task SaveFileAsync(Stream content, string fileName,
        CancellationToken ct = default)
    {
        if (!templateExtensions.Contains(Path.GetExtension(fileName)))
        {
            throw new InvalidOperationException("Only .pptx and .potx templates are supported.");
        }

        var dir = GetPathTemplates();
        Directory.CreateDirectory(dir);

        var path = Path.Combine(dir, Path.GetFileName(fileName));

        await using var fs = File.Create(path);
        await content.CopyToAsync(fs, ct);
    }

    #endregion Public Methods

    #region Private Methods

    private static string OrDefault(string? value, string fallback)
    {
        return string.IsNullOrWhiteSpace(value)
            ? fallback
            : value.Trim();
    }

    private string GetFolder(string configKey)
    {
        var configValue = configuration[configKey];

        if (!string.IsNullOrWhiteSpace(configValue))
        {
            return Path.IsPathRooted(configValue)
                ? configValue
                : Path.Combine(AppContext.BaseDirectory, configValue);
        }

        return Path.Combine(
            AppContext.BaseDirectory,
            "export");
    }

    #endregion Private Methods
}
