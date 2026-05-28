namespace NotionVectorStore.Core.Models;

public record SearchResult(string PageTitle, string PageId, string Text, double Score);
