using System.Text.Json.Serialization;
using PubQuizCreator.Core;

namespace PubQuizCreator.Services.App.Models
{
    internal sealed class OllamaEmbedRequest
    {
        #region Public Properties

        [JsonPropertyName("input")]
        public string Input { get; set; } = "";

        [JsonPropertyName("model")]
        public string Model { get; set; } = Constants.EmbeddingDefaultModel;

        #endregion Public Properties
    }
}
