using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using NotionVectorStore.Core.Interfaces;
using NotionVectorStore.Core.Models;
using NotionVectorStore.McpServer.Services;
using NSubstitute;

namespace NotionVectorStore.McpServer.Tests.Services;

public class PageTreeServiceTests : IDisposable
{
    private readonly string _tempFile = Path.Combine(Path.GetTempPath(), $"wiki-pagetree-{Guid.NewGuid()}.json");
    private readonly INotionClient _notionClient = Substitute.For<INotionClient>();

    private PageTreeService CreateSut()
    {
        var services = new ServiceCollection()
            .AddSingleton(_notionClient)
            .BuildServiceProvider();
        return new PageTreeService(services, treePath: _tempFile);
    }

    public void Dispose()
    {
        if (File.Exists(_tempFile)) File.Delete(_tempFile);
    }

    [Fact]
    public void GetTree_WhenNoFileExists_ReturnsNull()
    {
        var svc = CreateSut();

        svc.GetTree().Should().BeNull();
    }

    [Fact]
    public async Task MapTreeAsync_SavesDiscoveredTree()
    {
        _notionClient.GetPageTreeAsync("root-1", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<PageTreeNode>>(
            [
                new PageTreeNode("root-1", "Root", null, true),
                new PageTreeNode("child-1", "Child", "root-1", true)
            ]));
        var svc = CreateSut();

        var tree = await svc.MapTreeAsync("root-1");

        tree.RootPageId.Should().Be("root-1");
        tree.Nodes.Should().HaveCount(2);
        svc.GetTree().Should().NotBeNull();
        File.Exists(_tempFile).Should().BeTrue();
    }

    [Fact]
    public async Task MapTreeAsync_ReMapping_PreservesExistingCheckedState()
    {
        _notionClient.GetPageTreeAsync("root-1", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<PageTreeNode>>(
            [
                new PageTreeNode("root-1", "Root", null, true),
                new PageTreeNode("child-1", "Child", "root-1", true)
            ]));
        var svc = CreateSut();
        await svc.MapTreeAsync("root-1");
        await svc.SetCheckedAsync("child-1", false);

        _notionClient.GetPageTreeAsync("root-1", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<PageTreeNode>>(
            [
                new PageTreeNode("root-1", "Root", null, true),
                new PageTreeNode("child-1", "Child", "root-1", true),
                new PageTreeNode("new-page", "New Page", "root-1", true)
            ]));

        var remapped = await svc.MapTreeAsync("root-1");

        remapped.Nodes.Single(n => n.Id == "child-1").Checked.Should().BeFalse();
        remapped.Nodes.Single(n => n.Id == "new-page").Checked.Should().BeTrue();
    }

    [Fact]
    public async Task SetCheckedAsync_UncheckingParent_CascadesToDescendants()
    {
        _notionClient.GetPageTreeAsync("root-1", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<PageTreeNode>>(
            [
                new PageTreeNode("root-1", "Root", null, true),
                new PageTreeNode("child-1", "Child", "root-1", true),
                new PageTreeNode("grandchild-1", "Grandchild", "child-1", true)
            ]));
        var svc = CreateSut();
        await svc.MapTreeAsync("root-1");

        await svc.SetCheckedAsync("child-1", false);

        var tree = svc.GetTree()!;
        tree.Nodes.Single(n => n.Id == "child-1").Checked.Should().BeFalse();
        tree.Nodes.Single(n => n.Id == "grandchild-1").Checked.Should().BeFalse();
        tree.Nodes.Single(n => n.Id == "root-1").Checked.Should().BeTrue();
    }

    [Fact]
    public async Task SetCheckedAsync_CheckingParent_CascadesToDescendants()
    {
        _notionClient.GetPageTreeAsync("root-1", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<PageTreeNode>>(
            [
                new PageTreeNode("root-1", "Root", null, true),
                new PageTreeNode("child-1", "Child", "root-1", true),
                new PageTreeNode("grandchild-1", "Grandchild", "child-1", true)
            ]));
        var svc = CreateSut();
        await svc.MapTreeAsync("root-1");
        await svc.SetCheckedAsync("child-1", false);

        await svc.SetCheckedAsync("child-1", true);

        var tree = svc.GetTree()!;
        tree.Nodes.Single(n => n.Id == "child-1").Checked.Should().BeTrue();
        tree.Nodes.Single(n => n.Id == "grandchild-1").Checked.Should().BeTrue();
    }

    [Fact]
    public async Task GetCheckedPageIds_ReturnsOnlyCheckedIds()
    {
        _notionClient.GetPageTreeAsync("root-1", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<PageTreeNode>>(
            [
                new PageTreeNode("root-1", "Root", null, true),
                new PageTreeNode("child-1", "Child", "root-1", true)
            ]));
        var svc = CreateSut();
        await svc.MapTreeAsync("root-1");
        await svc.SetCheckedAsync("child-1", false);

        svc.GetCheckedPageIds().Should().BeEquivalentTo(["root-1"]);
    }

    [Fact]
    public async Task SetCheckedAsync_UnknownPageId_Throws()
    {
        _notionClient.GetPageTreeAsync("root-1", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<PageTreeNode>>(
                [new PageTreeNode("root-1", "Root", null, true)]));
        var svc = CreateSut();
        await svc.MapTreeAsync("root-1");

        var act = () => svc.SetCheckedAsync("does-not-exist", false);

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task SetCheckedAsync_BeforeAnyMap_Throws()
    {
        var svc = CreateSut();

        var act = () => svc.SetCheckedAsync("page-1", false);

        await act.Should().ThrowAsync<InvalidOperationException>();
    }
}
