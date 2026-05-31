using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NotionVectorStore.Core.Pipeline;

namespace NotionVectorStore.Ingest;

public class Worker(
    IngestPipelineBase pipeline,
    IConfiguration configuration,
    ILogger<Worker> logger,
    IHostApplicationLifetime lifetime) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var databaseIds = (configuration["NOTION_DATABASE_IDS"] ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var pageIds = (configuration["NOTION_PAGE_IDS"] ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (databaseIds.Length == 0 && pageIds.Length == 0)
        {
            logger.LogError("Neither NOTION_DATABASE_IDS nor NOTION_PAGE_IDS is configured");
            lifetime.StopApplication();
            return;
        }

        try
        {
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
