using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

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

        if (databaseIds.Length == 0)
        {
            logger.LogError("NOTION_DATABASE_IDS is not configured");
            lifetime.StopApplication();
            return;
        }

        try
        {
            await pipeline.RunAsync(databaseIds, stoppingToken);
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
