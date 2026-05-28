namespace NotionVectorStore.Core.Models;

public record NotionBlock(string Id, string Type, string Text, bool HasChildren);
