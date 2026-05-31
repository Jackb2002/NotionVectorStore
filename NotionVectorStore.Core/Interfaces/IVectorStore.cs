using NotionVectorStore.Core.Models;

namespace NotionVectorStore.Core.Interfaces;

public interface IVectorStore
{
    Task EnsureCollectionAsync(string collection, int vectorSize, CancellationToken cancellationToken = default);
    Task UpsertAsync(string collection, IReadOnlyList<VectorPoint> points, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SearchResult>> SearchAsync(string collection, float[] vector, int topK, CancellationToken cancellationToken = default);
    Task<DateTimeOffset?> GetPageLastEditedAsync(string collection, string pageId, CancellationToken cancellationToken = default);
    Task DeletePageAsync(string collection, string pageId, CancellationToken cancellationToken = default);
    Task<IReadOnlySet<string>> GetIndexedPageIdsAsync(string collection, CancellationToken cancellationToken = default);
    Task<int> GetChunkCountAsync(string collection, CancellationToken cancellationToken = default);
}
