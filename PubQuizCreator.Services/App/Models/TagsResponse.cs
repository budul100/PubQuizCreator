using System.Text.Json.Serialization;

namespace PubQuizCreator.Services.App.Models;

internal sealed record TagsResponse(
    [property: JsonPropertyName("models")] OllamaModel[]? Models);
