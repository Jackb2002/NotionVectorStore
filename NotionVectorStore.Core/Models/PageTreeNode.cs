namespace NotionVectorStore.Core.Models;

public record PageTreeNode(string Id, string Title, string? ParentId, bool Checked);
