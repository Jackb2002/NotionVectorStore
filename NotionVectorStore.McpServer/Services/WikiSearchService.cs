using NotionVectorStore.Core.Interfaces;

namespace NotionVectorStore.McpServer.Services;

public record WikiSearchResult(
    string PageTitle,
    string PageId,
    string Text,
    double Score,
    string NotionUrl);

public class WikiSearchService(IEmbeddingClient embeddingClient, IVectorStore vectorStore)
{
    private const string Collection = "notion_chunks";

    public async Task<IReadOnlyList<WikiSearchResult>> SearchAsync(
        string query, int topK, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(query)) return [];
        var embedding = await embeddingClient.EmbedAsync(query, cancellationToken);
        var results = await vectorStore.SearchAsync(Collection, embedding, topK, cancellationToken);
        return results.Select(r => new WikiSearchResult(
            PageTitle: r.PageTitle,
            PageId: r.PageId,
            Text: r.Text,
            Score: r.Score,
            NotionUrl: $"https://notion.so/{r.PageId.Replace("-", "")}"
        )).ToList();
    }
}
