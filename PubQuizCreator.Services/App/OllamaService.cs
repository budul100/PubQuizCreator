using System.Net.Http.Json;
using Microsoft.Extensions.Configuration;
using PubQuizCreator.Core;
using PubQuizCreator.Core.Interfaces;
using PubQuizCreator.Services.App.Models;

namespace PubQuizCreator.Services.App
{
    public class OllamaService(HttpClient httpClient, IConfiguration configuration)
        : IEmbeddingService
    {
        #region Private Fields

        private readonly string model = configuration["Ollama:EmbeddingModel"] ?? Constants.EmbeddingDefaultModel;

        #endregion Private Fields

        #region Public Methods

        public async Task<float[]> GetEmbeddingAsync(string text, CancellationToken ct = default)
        {
            var request = new OllamaEmbedRequest { Model = model, Input = text };

            using var response = await httpClient.PostAsJsonAsync("/api/embed", request, ct);
            response.EnsureSuccessStatusCode();

            var result = await response.Content.ReadFromJsonAsync<OllamaEmbedResponse>(ct)
                ?? throw new InvalidOperationException("Ollama returned an empty response.");

            var embedding = result.Embeddings?.FirstOrDefault();

            // A vector of another size would fail later at the database, so it is rejected here
            if (embedding == null
                || embedding.Length != Constants.EmbeddingDimensions)
            {
                throw new InvalidOperationException(
                    $"Ollama returned no embedding with {Constants.EmbeddingDimensions} dimensions.");
            }

            return embedding;
        }

        #endregion Public Methods
    }
}
