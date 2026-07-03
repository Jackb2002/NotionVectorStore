using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using NotionVectorStore.Core.Interfaces;

namespace NotionVectorStore.Core.Clients;

public class OllamaEmbeddingClient(HttpClient httpClient) : IEmbeddingClient
{
    // nomic-embed-text: 8192 token limit. At ~4 chars/token, cap at 6000 chars (~1500 tokens).
    private const int MaxChars = 6000;

    private static readonly HttpStatusCode[] RetryStatusCodes =
        [HttpStatusCode.ServiceUnavailable, HttpStatusCode.GatewayTimeout];

    public async Task<float[]> EmbedAsync(string text, CancellationToken cancellationToken = default)
    {
        if (text.Length > MaxChars)
            text = text[..MaxChars];

        var delay = TimeSpan.FromSeconds(2);
        const int maxRetries = 3;

        for (var attempt = 0; attempt <= maxRetries; attempt++)
        {
            HttpResponseMessage response;
            try
            {
                response = await httpClient.PostAsJsonAsync(
                "/api/embeddings",
                new { model = "nomic-embed-text", prompt = text },
                cancellationToken);
            }
            catch(HttpRequestException)
            {
                if (attempt >= maxRetries)
                    throw;
                await Task.Delay(delay, cancellationToken);
                delay *= 2;
                continue;
            }
            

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
