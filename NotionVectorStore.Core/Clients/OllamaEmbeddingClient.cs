using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using NotionVectorStore.Core.Interfaces;

namespace NotionVectorStore.Core.Clients;

public class OllamaEmbeddingClient(HttpClient httpClient) : IEmbeddingClient
{
    private static readonly HttpStatusCode[] RetryStatusCodes =
        [HttpStatusCode.InternalServerError, HttpStatusCode.ServiceUnavailable, HttpStatusCode.GatewayTimeout];

    public async Task<float[]> EmbedAsync(string text, CancellationToken cancellationToken = default)
    {
        var delay = TimeSpan.FromSeconds(2);
        const int maxRetries = 3;

        for (var attempt = 0; attempt <= maxRetries; attempt++)
        {
            var response = await httpClient.PostAsJsonAsync(
                "/api/embeddings",
                new { model = "nomic-embed-text", prompt = text },
                cancellationToken);

            if (response.IsSuccessStatusCode)
            {
                var result = await response.Content.ReadFromJsonAsync<OllamaResponse>(cancellationToken: cancellationToken)
                    ?? throw new InvalidOperationException("Null response from Ollama");
                return result.Embedding;
            }

            if (attempt >= maxRetries || !RetryStatusCodes.Contains(response.StatusCode))
            {
                var body = await response.Content.ReadAsStringAsync(cancellationToken);
                throw new HttpRequestException(
                    $"Ollama embedding failed after {attempt + 1} attempt(s) with {(int)response.StatusCode}: {body[..Math.Min(200, body.Length)]}");
            }

            await Task.Delay(delay, cancellationToken);
            delay *= 2;
        }

        throw new InvalidOperationException("Unreachable");
    }

    private record OllamaResponse([property: JsonPropertyName("embedding")] float[] Embedding);
}
