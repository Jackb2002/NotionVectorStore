using FluentAssertions;
using Microsoft.Extensions.Configuration;
using NotionVectorStore.McpServer.Services;

namespace NotionVectorStore.McpServer.Tests.Services;

public class SettingsServiceTests : IDisposable
{
    private readonly string _tempFile = Path.Combine(Path.GetTempPath(), $"wiki-settings-{Guid.NewGuid()}.json");
    private readonly IConfiguration _emptyConfig = new ConfigurationBuilder().Build();

    public void Dispose()
    {
        if (File.Exists(_tempFile)) File.Delete(_tempFile);
    }

    [Fact]
    public void GetSettings_WhenNoFileAndNoEnv_ReturnsDefaults()
    {
        var svc = new SettingsService(_emptyConfig, settingsPath: _tempFile);

        var s = svc.GetSettings();

        s.ChunkSize.Should().Be(200);
        s.ChunkOverlap.Should().Be(20);
        s.TopK.Should().Be(5);
        s.SyncSchedule.Should().Be("02:00");
        s.NotionPageIds.Should().BeEmpty();
        s.NotionDatabaseIds.Should().BeEmpty();
    }

    [Fact]
    public void GetSettings_WithEnvVars_ReturnsEnvValues()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["NOTION_PAGE_IDS"] = "page-a,page-b",
                ["CHUNK_SIZE"] = "300",
                ["SYNC_SCHEDULE"] = "03:30"
            })
            .Build();

        var svc = new SettingsService(config, settingsPath: _tempFile);
        var s = svc.GetSettings();

        s.NotionPageIds.Should().BeEquivalentTo(["page-a", "page-b"]);
        s.ChunkSize.Should().Be(300);
        s.SyncSchedule.Should().Be("03:30");
    }

    [Fact]
    public async Task SaveAsync_ThenGetSettings_ReturnsSavedValues()
    {
        var svc = new SettingsService(_emptyConfig, settingsPath: _tempFile);
        var toSave = new WikiSettings(
            NotionPageIds: ["p1", "p2"],
            NotionDatabaseIds: ["db1"],
            ChunkSize: 150,
            ChunkOverlap: 15,
            TopK: 8,
            SyncSchedule: "06:00");

        await svc.SaveAsync(toSave);
        var loaded = svc.GetSettings();

        loaded.NotionPageIds.Should().BeEquivalentTo(toSave.NotionPageIds);
        loaded.NotionDatabaseIds.Should().BeEquivalentTo(toSave.NotionDatabaseIds);
        loaded.ChunkSize.Should().Be(toSave.ChunkSize);
        loaded.ChunkOverlap.Should().Be(toSave.ChunkOverlap);
        loaded.TopK.Should().Be(toSave.TopK);
        loaded.SyncSchedule.Should().Be(toSave.SyncSchedule);
        File.Exists(_tempFile).Should().BeTrue();
    }

    [Fact]
    public void GetSettings_WhenFileExists_LoadsFromFile()
    {
        var saved = new WikiSettings(["pg1"], [], 100, 10, 3, "01:00");
        var json = System.Text.Json.JsonSerializer.Serialize(saved);
        File.WriteAllText(_tempFile, json);

        var svc = new SettingsService(_emptyConfig, settingsPath: _tempFile);
        var loaded = svc.GetSettings();

        loaded.NotionPageIds.Should().BeEquivalentTo(saved.NotionPageIds);
        loaded.NotionDatabaseIds.Should().BeEquivalentTo(saved.NotionDatabaseIds);
        loaded.ChunkSize.Should().Be(saved.ChunkSize);
        loaded.ChunkOverlap.Should().Be(saved.ChunkOverlap);
        loaded.TopK.Should().Be(saved.TopK);
        loaded.SyncSchedule.Should().Be(saved.SyncSchedule);
    }
}
