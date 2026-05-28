using FluentAssertions;
using NotionVectorStore.Core.Interfaces;
using NotionVectorStore.Core.Models;
using NotionVectorStore.McpServer.Tools;
using NSubstitute;

namespace NotionVectorStore.McpServer.Tests.Tools;

public class SearchNotionToolTests
{
    private readonly IEmbeddingClient _embedding = Substitute.For<IEmbeddingClient>();
    private readonly IVectorStore _store = Substitute.For<IVectorStore>();

    [Fact]
    public async Task SearchAsync_EmbedsThenSearches_ReturnsResults()
    {
        var vector = new float[] { 0.1f, 0.2f };
        _embedding.EmbedAsync("deployments", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(vector));
        _store.SearchAsync("notion_chunks", vector, 5, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<SearchResult>>(
            [
                new SearchResult("Engineering Runbook", "abc123", "relevant chunk", 0.91)
            ]));

        var tool = new SearchNotionTool(_embedding, _store);
        var response = await tool.SearchAsync("deployments");

        response.Results.Should().ContainSingle();
        response.Results[0].PageTitle.Should().Be("Engineering Runbook");
        response.Results[0].Score.Should().Be(0.91);
    }

    [Fact]
    public async Task SearchAsync_PassesTopKToVectorStore()
    {
        _embedding.EmbedAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new float[] { 0.1f }));
        _store.SearchAsync(Arg.Any<string>(), Arg.Any<float[]>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<SearchResult>>([]));

        var tool = new SearchNotionTool(_embedding, _store);
        await tool.SearchAsync("query", top_k: 10);

        await _store.Received(1).SearchAsync("notion_chunks", Arg.Any<float[]>(), 10, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SearchAsync_DefaultTopKIsFive()
    {
        _embedding.EmbedAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new float[] { 0.1f }));
        _store.SearchAsync(Arg.Any<string>(), Arg.Any<float[]>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<SearchResult>>([]));

        var tool = new SearchNotionTool(_embedding, _store);
        await tool.SearchAsync("query");

        await _store.Received(1).SearchAsync("notion_chunks", Arg.Any<float[]>(), 5, Arg.Any<CancellationToken>());
    }
}
