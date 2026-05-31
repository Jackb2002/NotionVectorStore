using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace NotionVectorStore.McpServer.Services;

public class SettingsService : ISettingsService
{
    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };
    private readonly string _settingsPath;
    private readonly Lock _lock = new();
    private WikiSettings _cached;

    // Synchronous file I/O is intentional here — constructors cannot be async.
    public SettingsService(IConfiguration configuration, string settingsPath = "/data/settings.json")
    {
        _settingsPath = settingsPath;
        _cached = File.Exists(_settingsPath)
            ? JsonSerializer.Deserialize<WikiSettings>(File.ReadAllText(_settingsPath)) ?? BuildFromEnv(configuration)
            : BuildFromEnv(configuration);
    }

    public WikiSettings GetSettings() { lock (_lock) return _cached; }

    public async Task SaveAsync(WikiSettings settings)
    {
        var dir = Path.GetDirectoryName(_settingsPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var json = JsonSerializer.Serialize(settings, WriteOptions);
        await File.WriteAllTextAsync(_settingsPath, json);
        lock (_lock) _cached = settings;
    }

    private static WikiSettings BuildFromEnv(IConfiguration config) => new(
        NotionPageIds: Split(config["NOTION_PAGE_IDS"]),
        NotionDatabaseIds: Split(config["NOTION_DATABASE_IDS"]),
        ChunkSize: config.GetValue("CHUNK_SIZE", 200),
        ChunkOverlap: config.GetValue("CHUNK_OVERLAP", 20),
        TopK: config.GetValue("TOP_K", 5),
        SyncSchedule: config["SYNC_SCHEDULE"] ?? "02:00");

    private static string[] Split(string? value) =>
        (value ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
