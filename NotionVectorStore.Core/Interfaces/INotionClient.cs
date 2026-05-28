using NotionVectorStore.Core.Models;

namespace NotionVectorStore.Core.Interfaces;

public interface INotionClient
{
    Task<IReadOnlyList<NotionPage>> QueryDatabaseAsync(string databaseId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<NotionBlock>> GetAllBlocksAsync(string pageId, CancellationToken cancellationToken = default);
}
