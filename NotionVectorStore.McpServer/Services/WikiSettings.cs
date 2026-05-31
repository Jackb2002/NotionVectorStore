namespace NotionVectorStore.McpServer.Services;

public record WikiSettings(
    string[] NotionPageIds,
    string[] NotionDatabaseIds,
    int ChunkSize,
    int ChunkOverlap,
    int TopK,
    string SyncSchedule);

public interface ISettingsService
{
    WikiSettings GetSettings();
    Task SaveAsync(WikiSettings settings);
}
