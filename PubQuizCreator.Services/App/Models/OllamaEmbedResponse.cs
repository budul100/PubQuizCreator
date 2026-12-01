using System.Text.Json.Serialization;

namespace PubQuizCreator.Services.App.Models
{
    internal sealed class OllamaEmbedResponse
    {
        #region Public Properties

        [JsonPropertyName("embeddings")]
        public float[][] Embeddings { get; set; } = [];

        #endregion Public Properties
    }
}
