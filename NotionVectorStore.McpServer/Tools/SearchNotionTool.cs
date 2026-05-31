using System.ComponentModel;
using ModelContextProtocol.Server;
using NotionVectorStore.Core.Interfaces;
using NotionVectorStore.Core.Models;

namespace NotionVectorStore.McpServer.Tools;

[McpServerToolType]
public sealed class SearchNotionTool(IEmbeddingClient embeddingClient, IVectorStore vectorStore)
{
    private const string Collection = "notion_chunks";

    [McpServerTool(Name = "search_wiki")]
    [Description("Semantically search the internal company wiki (indexed from Notion). Returns the most relevant text chunks for a given query.")]
    public async Task<SearchResponse> SearchAsync(
        [Description("The search query")] string query,
        [Description("Number of results to return")] int top_k = 5,
        CancellationToken cancellationToken = default)
    {
        var embedding = await embeddingClient.EmbedAsync(query, cancellationToken);
        var results = await vectorStore.SearchAsync(Collection, embedding, top_k, cancellationToken);
        return new SearchResponse(results);
    }
}

public record SearchResponse(IReadOnlyList<SearchResult> Results);
