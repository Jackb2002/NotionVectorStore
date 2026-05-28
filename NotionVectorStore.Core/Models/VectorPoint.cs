namespace NotionVectorStore.Core.Models;

public record VectorPoint(Guid Id, IReadOnlyList<float> Vector, ChunkMetadata Metadata);
