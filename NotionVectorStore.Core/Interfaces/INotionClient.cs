using NotionVectorStore.Core.Models;

namespace NotionVectorStore.Core.Interfaces;

public interface INotionClient
{
    Task<IReadOnlyList<NotionPage>> QueryDatabaseAsync(string databaseId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<NotionBlock>> GetAllBlocksAsync(string pageId, CancellationToken cancellationToken = default);
    Task<NotionPage> GetPageAsync(string pageId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PageTreeNode>> GetPageTreeAsync(string rootPageId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<NotionBlock>> GetPageContentAsync(string pageId, CancellationToken cancellationToken = default);
}
