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

    public async Task<DateTimeOffset?> GetPageLastEditedAsync(string collection, string pageId, CancellationToken cancellationToken = default)
    {
        var response = await httpClient.PostAsJsonAsync(
            $"/collections/{collection}/points/scroll",
            new
            {
                filter = new { must = new[] { new { key = "page_id", match = new { value = pageId } } } },
                limit = 1,
                with_payload = new[] { "page_last_edited" },
                with_vector = false
            },
            cancellationToken);
        response.EnsureSuccessStatusCode();

        var result = await response.Content.ReadFromJsonAsync<QdrantScrollResponse>(cancellationToken: cancellationToken)
            ?? throw new InvalidOperationException("Null scroll response from Qdrant");

        var point = result.Result.Points.FirstOrDefault();
        if (point is null) return null;

        return point.Payload.TryGetValue("page_last_edited", out var el)
            && el.GetString() is { } raw
            && DateTimeOffset.TryParse(raw, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out var parsed)
            ? parsed
            : null;
    }

    public async Task DeletePageAsync(string collection, string pageId, CancellationToken cancellationToken = default)
    {
        var response = await httpClient.PostAsJsonAsync(
            $"/collections/{collection}/points/delete",
            new
            {
                filter = new { must = new[] { new { key = "page_id", match = new { value = pageId } } } }
            },
            cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<IReadOnlySet<string>> GetIndexedPageIdsAsync(string collection, CancellationToken cancellationToken = default)
    {
        var pageIds = new HashSet<string>();
        string? offset = null;

        while (true)
        {
            var response = await httpClient.PostAsJsonAsync(
                $"/collections/{collection}/points/scroll",
                new { limit = 1000, with_payload = new[] { "page_id" }, with_vector = false, offset },
                cancellationToken);
            response.EnsureSuccessStatusCode();

            var result = await response.Content.ReadFromJsonAsync<QdrantScrollResponse>(cancellationToken: cancellationToken)
                ?? throw new InvalidOperationException("Null scroll response from Qdrant");

            foreach (var point in result.Result.Points)
                if (point.Payload.TryGetValue("page_id", out var el) && el.GetString() is { } id)
                    pageIds.Add(id);

            var next = result.Result.NextPageOffset;
            if (next is null || next.Value.ValueKind == System.Text.Json.JsonValueKind.Null)
                break;

            // next_page_offset mirrors the point ID type; this project uses string UUIDs so GetString() is safe
            offset = next.Value.GetString();
            if (offset is null) break;
        }

        return pageIds;
    }

    public async Task<int> GetChunkCountAsync(string collection, CancellationToken cancellationToken = default)
    {
        var response = await httpClient.GetAsync($"/collections/{collection}", cancellationToken);
        if (!response.IsSuccessStatusCode) return 0;
        var result = await response.Content.ReadFromJsonAsync<QdrantCollectionInfoResponse>(cancellationToken: cancellationToken);
        return result?.Result?.VectorsCount ?? 0;
    }

    private record QdrantCollectionInfoResponse(
        [property: JsonPropertyName("result")] QdrantCollectionResult? Result);

    private record QdrantCollectionResult(
        [property: JsonPropertyName("vectors_count")] int VectorsCount);

    private record QdrantSearchResponse(
        [property: JsonPropertyName("result")] List<QdrantScoredPoint> Result);

    private record QdrantScoredPoint(
        [property: JsonPropertyName("score")] double Score,
        [property: JsonPropertyName("payload")] Dictionary<string, JsonElement> Payload);

    private record QdrantScrollResponse(
        [property: JsonPropertyName("result")] QdrantScrollResult Result);

    private record QdrantScrollResult(
        [property: JsonPropertyName("points")] List<QdrantScrollPoint> Points,
        [property: JsonPropertyName("next_page_offset")] JsonElement? NextPageOffset);

    private record QdrantScrollPoint(
        [property: JsonPropertyName("id")] string Id,
        [property: JsonPropertyName("payload")] Dictionary<string, JsonElement> Payload);
}
