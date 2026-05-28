using System.Net.Http.Json;
using System.Text.Json.Serialization;
using NotionVectorStore.Core.Interfaces;

namespace NotionVectorStore.Core.Clients;

public class OllamaEmbeddingClient(HttpClient httpClient) : IEmbeddingClient
{
    public async Task<float[]> EmbedAsync(string text, CancellationToken cancellationToken = default)
    {
        var response = await httpClient.PostAsJsonAsync(
            "/api/embeddings",
            new { model = "nomic-embed-text", prompt = text },
            cancellationToken);

        response.EnsureSuccessStatusCode();

        var result = await response.Content.ReadFromJsonAsync<OllamaResponse>(cancellationToken: cancellationToken)
            ?? throw new InvalidOperationException("Null response from Ollama");

        return result.Embedding;
    }

    private record OllamaResponse([property: JsonPropertyName("embedding")] float[] Embedding);
}
