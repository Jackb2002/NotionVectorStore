using NotionVectorStore.Core.Models;

namespace NotionVectorStore.Core.Interfaces;

public interface IVectorStore
{
    Task EnsureCollectionAsync(string collection, int vectorSize, CancellationToken cancellationToken = default);
    Task UpsertAsync(string collection, IReadOnlyList<VectorPoint> points, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SearchResult>> SearchAsync(string collection, float[] vector, int topK, CancellationToken cancellationToken = default);
}
