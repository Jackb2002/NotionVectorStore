using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using NotionVectorStore.Core.Interfaces;
using NotionVectorStore.Core.Models;

namespace NotionVectorStore.Core.Clients;

public class QdrantVectorStore(HttpClient httpClient) : IVectorStore
{
    public async Task EnsureCollectionAsync(string collection, int vectorSize, CancellationToken cancellationToken = default)
    {
        var check = await httpClient.GetAsync($"/collections/{collection}", cancellationToken);
        if (check.IsSuccessStatusCode) return;

        var response = await httpClient.PutAsJsonAsync(
            $"/collections/{collection}",
            new { vectors = new { size = vectorSize, distance = "Cosine" } },
            cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task UpsertAsync(string collection, IReadOnlyList<VectorPoint> points, CancellationToken cancellationToken = default)
    {
        var payload = new
        {
            points = points.Select(p => new
            {
                id = p.Id.ToString(),
                vector = p.Vector,
                payload = new
                {
                    page_id = p.Metadata.PageId,
                    page_title = p.Metadata.PageTitle,
                    chunk_index = p.Metadata.ChunkIndex,
                    text = p.Metadata.Text,
                    last_synced = p.Metadata.LastSynced.ToString("O"),
                    page_last_edited = p.Metadata.PageLastEdited.ToString("O")
                }
            }).ToArray()
        };

        var response = await httpClient.PutAsJsonAsync($"/collections/{collection}/points?wait=true", payload, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<IReadOnlyList<SearchResult>> SearchAsync(string collection, float[] vector, int topK, CancellationToken cancellationToken = default)
    {
        var response = await httpClient.PostAsJsonAsync(
            $"/collections/{collection}/points/search",
            new { vector, limit = topK, with_payload = true },
            cancellationToken);
        response.EnsureSuccessStatusCode();

        var result = await response.Content.ReadFromJsonAsync<QdrantSearchResponse>(cancellationToken: cancellationToken)
            ?? throw new InvalidOperationException("Null response from Qdrant");

        return result.Result.Select(r => new SearchResult(
            PageTitle: r.Payload["page_title"].GetString() ?? "",
            PageId: r.Payload["page_id"].GetString() ?? "",
            Text: r.Payload["text"].GetString() ?? "",
            Score: r.Score
        )).ToList();
    }

    private record QdrantSearchResponse(
        [property: JsonPropertyName("result")] List<QdrantScoredPoint> Result);

    private record QdrantScoredPoint(
        [property: JsonPropertyName("score")] double Score,
        [property: JsonPropertyName("payload")] Dictionary<string, JsonElement> Payload);
}
