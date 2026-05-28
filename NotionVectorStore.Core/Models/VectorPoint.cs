namespace NotionVectorStore.Core.Models;

public record VectorPoint(Guid Id, float[] Vector, ChunkMetadata Metadata);
