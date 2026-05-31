using FluentAssertions;
using NotionVectorStore.Core.Interfaces;
using NotionVectorStore.Core.Models;
using NotionVectorStore.McpServer.Services;
using NSubstitute;

namespace NotionVectorStore.McpServer.Tests.Services;

public class WikiSearchServiceTests
{
    private readonly IEmbeddingClient _embedding = Substitute.For<IEmbeddingClient>();
    private readonly IVectorStore _store = Substitute.For<IVectorStore>();

    [Fact]
    public async Task SearchAsync_EmbedsThenSearches_ReturnsMappedResults()
    {
        var vector = new float[] { 0.1f, 0.2f };
        _embedding.EmbedAsync("nuvei", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(vector));
        _store.SearchAsync("notion_chunks", vector, 5, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<SearchResult>>(
            [
                new SearchResult("Central Payments", "abc-def-123", "Nuvei requires a POST...", 0.92)
            ]));

        var svc = new WikiSearchService(_embedding, _store);
        var results = await svc.SearchAsync("nuvei", topK: 5);

        results.Should().ContainSingle();
        results[0].PageTitle.Should().Be("Central Payments");
        results[0].Score.Should().Be(0.92);
        results[0].Text.Should().Be("Nuvei requires a POST...");
    }

    [Fact]
    public async Task SearchAsync_BuildsCorrectNotionUrl_StripsDashes()
    {
        _embedding.EmbedAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new float[] { 0.1f }));
        _store.SearchAsync(Arg.Any<string>(), Arg.Any<float[]>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<SearchResult>>(
            [
                new SearchResult("Page", "abcd-1234-efgh-5678", "text", 0.8)
            ]));

        var svc = new WikiSearchService(_embedding, _store);
        var results = await svc.SearchAsync("query", topK: 1);

        results[0].NotionUrl.Should().Be("https://notion.so/abcd1234efgh5678");
    }

    [Fact]
    public async Task SearchAsync_PassesTopKToVectorStore()
    {
        _embedding.EmbedAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new float[] { 0.1f }));
        _store.SearchAsync(Arg.Any<string>(), Arg.Any<float[]>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<SearchResult>>([]));

        var svc = new WikiSearchService(_embedding, _store);
        await svc.SearchAsync("q", topK: 10);

        await _store.Received(1).SearchAsync("notion_chunks", Arg.Any<float[]>(), 10, Arg.Any<CancellationToken>());
    }
}
