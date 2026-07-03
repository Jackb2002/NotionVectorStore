using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NotionVectorStore.Core.Pipeline;

namespace NotionVectorStore.McpServer.Services;

public class SyncService(
    IServiceProvider services,
    ISettingsService settingsService,
    IPageTreeService pageTreeService,
    ILogger<SyncService> logger) : BackgroundService
{
    private readonly SemaphoreSlim _runLock = new(1, 1);

    public event Action? StateChanged;
    public DateTimeOffset? LastSyncTime { get; private set; }
    public string? LastSyncError { get; private set; }
    public bool IsRunning { get; private set; }

    public DateTimeOffset? NextSyncTime
    {
        get
        {
            var schedule = settingsService.GetSettings().SyncSchedule;
            if (!TimeOnly.TryParse(schedule, out var time)) return null;
            var today = DateTime.Today.Add(time.ToTimeSpan());
            return today > DateTime.Now ? today : today.AddDays(1);
        }
    }

    public async Task TriggerAsync(CancellationToken cancellationToken = default)
    {
        if (!await _runLock.WaitAsync(0, cancellationToken)) return;
        try { await RunSyncAsync(cancellationToken); }
        finally { _runLock.Release(); }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken); }
            catch (OperationCanceledException) { break; }

            var schedule = settingsService.GetSettings().SyncSchedule;
            if (!TimeOnly.TryParse(schedule, out var time)) continue;
            var now = TimeOnly.FromDateTime(DateTime.Now);
            if (now.Hour != time.Hour || now.Minute != time.Minute) continue;

            if (!await _runLock.WaitAsync(0, stoppingToken)) continue;
            try { await RunSyncAsync(stoppingToken); }
            finally { _runLock.Release(); }
        }
    }

    private async Task RunSyncAsync(CancellationToken cancellationToken)
    {
        IsRunning = true;
        LastSyncError = null;
        StateChanged?.Invoke();

        try
        {
            using var scope = services.CreateScope();
            var pipeline = scope.ServiceProvider.GetRequiredService<IngestPipelineBase>();
            var settings = settingsService.GetSettings();
            var pageIds = pageTreeService.GetCheckedPageIds();
            await pipeline.RunAsync(settings.NotionDatabaseIds, pageIds, cancellationToken);
            LastSyncTime = DateTimeOffset.UtcNow;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Sync failed");
            LastSyncError = ex.Message;
        }
        finally
        {
            IsRunning = false;
            StateChanged?.Invoke();
        }
    }
}
