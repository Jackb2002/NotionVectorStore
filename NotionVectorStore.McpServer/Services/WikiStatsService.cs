using NotionVectorStore.Core.Interfaces;

namespace NotionVectorStore.McpServer.Services;

public record WikiStats(int PageCount, int ChunkCount, bool QdrantHealthy, bool OllamaHealthy);

public class WikiStatsService(IVectorStore vectorStore, HttpClient ollamaClient)
{
    private const string Collection = "notion_chunks";
    private WikiStats? _cache;
    private DateTimeOffset _cacheExpiry;

    public void InvalidateCache() => _cache = null;

    public async Task<WikiStats> GetStatsAsync(CancellationToken cancellationToken = default)
    {
        if (_cache is not null && DateTimeOffset.UtcNow < _cacheExpiry)
            return _cache;

        var qdrantHealthy = true;
        var ollamaHealthy = true;
        var pageCount = 0;
        var chunkCount = 0;

        try
        {
            var pageIds = await vectorStore.GetIndexedPageIdsAsync(Collection, cancellationToken);
            pageCount = pageIds.Count;
            chunkCount = await vectorStore.GetChunkCountAsync(Collection, cancellationToken);
        }
        catch { qdrantHealthy = false; }

        try
        {
            var response = await ollamaClient.GetAsync("/api/tags", cancellationToken);
            ollamaHealthy = response.IsSuccessStatusCode;
        }
        catch { ollamaHealthy = false; }

        _cache = new WikiStats(pageCount, chunkCount, qdrantHealthy, ollamaHealthy);
        _cacheExpiry = DateTimeOffset.UtcNow.AddSeconds(30);
        return _cache;
    }
}
