using Microsoft.Extensions.Logging;
using NotionVectorStore.Core.Chunking;
using NotionVectorStore.Core.Interfaces;
using NotionVectorStore.Core.Models;

namespace NotionVectorStore.Core.Pipeline;

public class IngestPipeline(
    INotionClient notionClient,
    IEmbeddingClient embeddingClient,
    IVectorStore vectorStore,
    TextChunker chunker,
    ILogger<IngestPipeline> logger) : IngestPipelineBase
{
    private const string Collection = "notion_chunks";
    private const int VectorSize = 768;

    public override async Task RunAsync(IEnumerable<string> databaseIds, IEnumerable<string> pageIds, CancellationToken cancellationToken = default)
    {
        await vectorStore.EnsureCollectionAsync(Collection, VectorSize, cancellationToken);
        var processedPageIds = new HashSet<string>();

        foreach (var dbId in databaseIds)
        {
            logger.LogInformation("Syncing database {DatabaseId}", dbId);
            var pages = await notionClient.QueryDatabaseAsync(dbId, cancellationToken);
            logger.LogInformation("Found {Count} pages in database", pages.Count);

            for (var i = 0; i < pages.Count; i++)
            {
                var page = pages[i];
                logger.LogInformation("[{Current}/{Total}] {PageTitle}", i + 1, pages.Count, page.Title);
                await IngestPageAsync(page, useContentOnly: false, cancellationToken);
                processedPageIds.Add(page.Id);
            }
        }

        foreach (var rootId in pageIds)
        {
            logger.LogInformation("Syncing page tree {PageId}", rootId);
            var pages = await notionClient.GetDescendantPagesAsync(rootId, cancellationToken);
            logger.LogInformation("Found {Count} pages in tree", pages.Count);

            for (var i = 0; i < pages.Count; i++)
            {
                var page = pages[i];
                logger.LogInformation("[{Current}/{Total}] {PageTitle}", i + 1, pages.Count, page.Title);
                await IngestPageAsync(page, useContentOnly: true, cancellationToken);
                processedPageIds.Add(page.Id);
            }
        }

        var indexedIds = await vectorStore.GetIndexedPageIdsAsync(Collection, cancellationToken);
        var orphanedIds = indexedIds.Except(processedPageIds).ToList();
        if (orphanedIds.Count > 0)
        {
            logger.LogInformation("Removing {Count} orphaned pages from index", orphanedIds.Count);
            foreach (var id in orphanedIds)
                await vectorStore.DeletePageAsync(Collection, id, cancellationToken);
        }
    }

    private async Task IngestPageAsync(NotionPage page, bool useContentOnly, CancellationToken cancellationToken)
    {
        var stored = await vectorStore.GetPageLastEditedAsync(Collection, page.Id, cancellationToken);
        if (stored.HasValue && stored.Value >= page.LastEditedTime)
        {
            logger.LogInformation("  → skipped (unchanged) {PageTitle}", page.Title);
            return;
        }

        if (stored.HasValue)
            await vectorStore.DeletePageAsync(Collection, page.Id, cancellationToken);

        var blocks = useContentOnly
            ? await notionClient.GetPageContentAsync(page.Id, cancellationToken)
            : await notionClient.GetAllBlocksAsync(page.Id, cancellationToken);

        var text = string.Join("\n", blocks.Select(b => b.Text).Where(t => !string.IsNullOrWhiteSpace(t)));

        if (string.IsNullOrWhiteSpace(text))
        {
            logger.LogDebug("Skipping empty page {PageId}", page.Id);
            return;
        }

        var chunks = chunker.Chunk(text);
        var now = DateTimeOffset.UtcNow;
        var points = new List<VectorPoint>(chunks.Count);

        for (var i = 0; i < chunks.Count; i++)
        {
            var embedding = await embeddingClient.EmbedAsync(chunks[i], cancellationToken);
            points.Add(new VectorPoint(Guid.NewGuid(), embedding,
                new ChunkMetadata(page.Id, page.Title, i, chunks[i], now, page.LastEditedTime)));
        }

        await vectorStore.UpsertAsync(Collection, points, cancellationToken);
        logger.LogInformation("  → ingested ({ChunkCount} chunks)", chunks.Count);
    }
}
