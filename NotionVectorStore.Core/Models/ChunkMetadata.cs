namespace NotionVectorStore.Core.Models;

public record ChunkMetadata(
    string PageId,
    string PageTitle,
    int ChunkIndex,
    string Text,
    DateTimeOffset LastSynced,
    DateTimeOffset PageLastEdited);
