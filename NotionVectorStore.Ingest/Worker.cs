using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NotionVectorStore.Core.Interfaces;
using NotionVectorStore.Core.Pipeline;

namespace NotionVectorStore.Ingest;

public class Worker(
    IngestPipelineBase pipeline,
    INotionClient notionClient,
    IConfiguration configuration,
    ILogger<Worker> logger,
    IHostApplicationLifetime lifetime) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var databaseIds = (configuration["NOTION_DATABASE_IDS"] ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var rootPageIds = (configuration["NOTION_PAGE_IDS"] ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (databaseIds.Length == 0 && rootPageIds.Length == 0)
        {
            logger.LogError("Neither NOTION_DATABASE_IDS nor NOTION_PAGE_IDS is configured");
            lifetime.StopApplication();
            return;
        }

        try
        {
            var pageIds = new List<string>();
            foreach (var rootId in rootPageIds)
            {
                var tree = await notionClient.GetPageTreeAsync(rootId, stoppingToken);
                pageIds.AddRange(tree.Select(n => n.Id));
            }

            await pipeline.RunAsync(databaseIds, pageIds, stoppingToken);
            logger.LogInformation("Sync complete");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Sync failed");
        }
        finally
        {
            lifetime.StopApplication();
        }
    }
}
