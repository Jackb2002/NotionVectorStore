using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NotionVectorStore.Core.Chunking;
using NotionVectorStore.Core.Interfaces;
using NotionVectorStore.Core.Models;
using NotionVectorStore.Ingest;
using NSubstitute;

namespace NotionVectorStore.Ingest.Tests;

public class IngestPipelineTests
{
    private readonly INotionClient _notion = Substitute.For<INotionClient>();
    private readonly IEmbeddingClient _embedding = Substitute.For<IEmbeddingClient>();
    private readonly IVectorStore _store = Substitute.For<IVectorStore>();
    private readonly TextChunker _chunker = new(chunkSize: 5, overlap: 1);
    private readonly NullLogger<IngestPipeline> _logger = new();

    private IngestPipeline CreateSut() => new(_notion, _embedding, _store, _chunker, _logger);

    [Fact]
    public async Task RunAsync_EnsuresCollectionBeforeProcessing()
    {
        _notion.QueryDatabaseAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<NotionPage>>([]));

        await CreateSut().RunAsync(["db-1"], []);

        await _store.Received(1).EnsureCollectionAsync("notion_chunks", 768, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RunAsync_EmptyPageText_SkipsUpsert()
    {
        _notion.QueryDatabaseAsync("db-1", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<NotionPage>>(
                [new NotionPage("p1", "Empty Page", DateTimeOffset.UtcNow)]));
        _notion.GetAllBlocksAsync("p1", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<NotionBlock>>(
                [new NotionBlock("b1", "paragraph", "   ", false)]));

        await CreateSut().RunAsync(["db-1"], []);

        await _store.DidNotReceive().UpsertAsync(Arg.Any<string>(), Arg.Any<IReadOnlyList<VectorPoint>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RunAsync_PageWithText_EmbedsAndUpserts()
    {
        _notion.QueryDatabaseAsync("db-1", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<NotionPage>>(
                [new NotionPage("p1", "My Page", DateTimeOffset.UtcNow)]));
        _notion.GetAllBlocksAsync("p1", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<NotionBlock>>(
                [new NotionBlock("b1", "paragraph", "hello world this is a test sentence for chunking", false)]));
        _embedding.EmbedAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new float[] { 0.1f, 0.2f }));

        await CreateSut().RunAsync(["db-1"], []);

        await _embedding.Received().EmbedAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
        await _store.Received(1).UpsertAsync(
            "notion_chunks",
            Arg.Is<IReadOnlyList<VectorPoint>>(pts => pts.Count > 0),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RunAsync_UpsertedPoints_HaveCorrectMetadata()
    {
        _notion.QueryDatabaseAsync("db-1", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<NotionPage>>(
                [new NotionPage("page-id-1", "Titled Page", DateTimeOffset.UtcNow)]));
        _notion.GetAllBlocksAsync("page-id-1", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<NotionBlock>>(
                [new NotionBlock("b1", "paragraph", "short text", false)]));
        _embedding.EmbedAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new float[] { 1f }));

        IReadOnlyList<VectorPoint>? capturedPoints = null;
        await _store.UpsertAsync(
            Arg.Any<string>(),
            Arg.Do<IReadOnlyList<VectorPoint>>(pts => capturedPoints = pts),
            Arg.Any<CancellationToken>());

        await CreateSut().RunAsync(["db-1"], []);

        capturedPoints.Should().ContainSingle();
        capturedPoints![0].Metadata.PageId.Should().Be("page-id-1");
        capturedPoints![0].Metadata.PageTitle.Should().Be("Titled Page");
        capturedPoints![0].Metadata.ChunkIndex.Should().Be(0);
        capturedPoints![0].Metadata.Text.Should().Be("short text");
        capturedPoints![0].Metadata.LastSynced.Should().BeCloseTo(DateTimeOffset.UtcNow, TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task RunAsync_MultipleDatabases_ProcessesAll()
    {
        foreach (var db in new[] { "db-1", "db-2" })
            _notion.QueryDatabaseAsync(db, Arg.Any<CancellationToken>())
                .Returns(Task.FromResult<IReadOnlyList<NotionPage>>([]));

        await CreateSut().RunAsync(["db-1", "db-2"], []);

        await _notion.Received(1).QueryDatabaseAsync("db-1", Arg.Any<CancellationToken>());
        await _notion.Received(1).QueryDatabaseAsync("db-2", Arg.Any<CancellationToken>());
    }
}
