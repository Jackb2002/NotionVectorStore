using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using NotionVectorStore.Core.Interfaces;
using NotionVectorStore.Core.Models;

namespace NotionVectorStore.McpServer.Services;

public record PageTree(string RootPageId, IReadOnlyList<PageTreeNode> Nodes);

public interface IPageTreeService
{
    PageTree? GetTree();
    Task<PageTree> MapTreeAsync(string rootPageId, CancellationToken cancellationToken = default);
    Task SetCheckedAsync(string pageId, bool value);
    IReadOnlyList<string> GetCheckedPageIds();
}

public class PageTreeService : IPageTreeService
{
    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };
    private readonly IServiceProvider _services;
    private readonly string _treePath;
    private readonly Lock _lock = new();
    private PageTree? _cached;

    // Synchronous file I/O is intentional here — constructors cannot be async.
    public PageTreeService(IServiceProvider services, string treePath = "/data/pagetree.json")
    {
        _services = services;
        _treePath = treePath;
        _cached = File.Exists(_treePath)
            ? JsonSerializer.Deserialize<PageTree>(File.ReadAllText(_treePath))
            : null;
    }

    public PageTree? GetTree() { lock (_lock) return _cached; }

    public async Task<PageTree> MapTreeAsync(string rootPageId, CancellationToken cancellationToken = default)
    {
        using var scope = _services.CreateScope();
        var notionClient = scope.ServiceProvider.GetRequiredService<INotionClient>();
        var discovered = await notionClient.GetPageTreeAsync(rootPageId, cancellationToken);

        var previousChecked = GetTree()?.Nodes.ToDictionary(n => n.Id, n => n.Checked)
            ?? new Dictionary<string, bool>();
        var merged = discovered
            .Select(n => previousChecked.TryGetValue(n.Id, out var wasChecked) ? n with { Checked = wasChecked } : n)
            .ToList();

        var tree = new PageTree(rootPageId, merged);
        await SaveAsync(tree);
        return tree;
    }

    public async Task SetCheckedAsync(string pageId, bool value)
    {
        var tree = GetTree() ?? throw new InvalidOperationException("No page tree has been mapped yet");
        if (tree.Nodes.All(n => n.Id != pageId))
            throw new InvalidOperationException($"Page {pageId} not found in tree");

        var toUpdate = new HashSet<string> { pageId };
        CollectDescendants(pageId, tree.Nodes, toUpdate);

        var updatedNodes = tree.Nodes.Select(n => toUpdate.Contains(n.Id) ? n with { Checked = value } : n).ToList();
        await SaveAsync(tree with { Nodes = updatedNodes });
    }

    public IReadOnlyList<string> GetCheckedPageIds() =>
        GetTree()?.Nodes.Where(n => n.Checked).Select(n => n.Id).ToList() ?? [];

    private static void CollectDescendants(string parentId, IReadOnlyList<PageTreeNode> nodes, HashSet<string> result)
    {
        foreach (var child in nodes.Where(n => n.ParentId == parentId))
            if (result.Add(child.Id))
                CollectDescendants(child.Id, nodes, result);
    }

    private async Task SaveAsync(PageTree tree)
    {
        var dir = Path.GetDirectoryName(_treePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var json = JsonSerializer.Serialize(tree, WriteOptions);
        await File.WriteAllTextAsync(_treePath, json);
        lock (_lock) _cached = tree;
    }
}
