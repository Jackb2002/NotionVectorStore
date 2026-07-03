using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NotionVectorStore.Core.Chunking;
using NotionVectorStore.Core.Interfaces;
using NotionVectorStore.Core.Models;
using NotionVectorStore.Core.Pipeline;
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

    private void SetupDefaultVectorStoreMocks()
    {
        _store.GetPageLastEditedAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<DateTimeOffset?>(null));
        _store.GetIndexedPageIdsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlySet<string>>(new HashSet<string>()));
    }

    [Fact]
    public async Task RunAsync_EnsuresCollectionBeforeProcessing()
    {
        SetupDefaultVectorStoreMocks();
        _notion.QueryDatabaseAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<NotionPage>>([]));

        await CreateSut().RunAsync(["db-1"], []);

        await _store.Received(1).EnsureCollectionAsync("notion_chunks", 768, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RunAsync_EmptyPageText_SkipsUpsert()
    {
        SetupDefaultVectorStoreMocks();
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
        SetupDefaultVectorStoreMocks();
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
        SetupDefaultVectorStoreMocks();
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
        SetupDefaultVectorStoreMocks();
        foreach (var db in new[] { "db-1", "db-2" })
            _notion.QueryDatabaseAsync(db, Arg.Any<CancellationToken>())
                .Returns(Task.FromResult<IReadOnlyList<NotionPage>>([]));

        await CreateSut().RunAsync(["db-1", "db-2"], []);

        await _notion.Received(1).QueryDatabaseAsync("db-1", Arg.Any<CancellationToken>());
        await _notion.Received(1).QueryDatabaseAsync("db-2", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RunAsync_SkipsPage_WhenLastEditedTimeUnchanged()
    {
        SetupDefaultVectorStoreMocks();
        var editedAt = new DateTimeOffset(2026, 5, 1, 10, 0, 0, TimeSpan.Zero);
        _notion.QueryDatabaseAsync("db-1", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<NotionPage>>(
                [new NotionPage("p1", "My Page", editedAt)]));
        _store.GetPageLastEditedAsync("notion_chunks", "p1", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<DateTimeOffset?>(editedAt));
        _store.GetIndexedPageIdsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlySet<string>>(new HashSet<string> { "p1" }));

        await CreateSut().RunAsync(["db-1"], []);

        await _notion.DidNotReceive().GetAllBlocksAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
        await _store.DidNotReceive().UpsertAsync(Arg.Any<string>(), Arg.Any<IReadOnlyList<VectorPoint>>(), Arg.Any<CancellationToken>());
        await _store.DidNotReceive().DeletePageAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RunAsync_DeletesAndReingests_WhenPageHasChanged()
    {
        SetupDefaultVectorStoreMocks();
        var oldTime = new DateTimeOffset(2026, 5, 1, 10, 0, 0, TimeSpan.Zero);
        var newTime = new DateTimeOffset(2026, 5, 2, 10, 0, 0, TimeSpan.Zero);
        _notion.QueryDatabaseAsync("db-1", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<NotionPage>>(
                [new NotionPage("p1", "My Page", newTime)]));
        _notion.GetAllBlocksAsync("p1", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<NotionBlock>>(
                [new NotionBlock("b1", "paragraph", "some updated content", false)]));
        _store.GetPageLastEditedAsync("notion_chunks", "p1", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<DateTimeOffset?>(oldTime));
        _store.GetIndexedPageIdsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlySet<string>>(new HashSet<string> { "p1" }));
        _embedding.EmbedAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new float[] { 0.1f }));

        await CreateSut().RunAsync(["db-1"], []);

        await _store.Received(1).DeletePageAsync("notion_chunks", "p1", Arg.Any<CancellationToken>());
        await _store.Received(1).UpsertAsync("notion_chunks", Arg.Any<IReadOnlyList<VectorPoint>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RunAsync_DoesNotDelete_WhenPageIsNew()
    {
        SetupDefaultVectorStoreMocks();
        _notion.QueryDatabaseAsync("db-1", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<NotionPage>>(
                [new NotionPage("p1", "New Page", DateTimeOffset.UtcNow)]));
        _notion.GetAllBlocksAsync("p1", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<NotionBlock>>(
                [new NotionBlock("b1", "paragraph", "brand new content", false)]));
        _store.GetPageLastEditedAsync("notion_chunks", "p1", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<DateTimeOffset?>(null));
        _store.GetIndexedPageIdsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlySet<string>>(new HashSet<string>()));
        _embedding.EmbedAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new float[] { 0.1f }));

        await CreateSut().RunAsync(["db-1"], []);

        await _store.DidNotReceive().DeletePageAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        await _store.Received(1).UpsertAsync(Arg.Any<string>(), Arg.Any<IReadOnlyList<VectorPoint>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RunAsync_DeletesOrphanedPages_NotInNotionAnymore()
    {
        SetupDefaultVectorStoreMocks();
        _notion.QueryDatabaseAsync("db-1", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<NotionPage>>(
                [new NotionPage("page-kept", "Kept Page", DateTimeOffset.UtcNow)]));
        _notion.GetAllBlocksAsync("page-kept", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<NotionBlock>>([]));
        _store.GetPageLastEditedAsync("notion_chunks", "page-kept", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<DateTimeOffset?>(null));
        _store.GetIndexedPageIdsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlySet<string>>(new HashSet<string> { "page-kept", "page-removed" }));

        await CreateSut().RunAsync(["db-1"], []);

        await _store.Received(1).DeletePageAsync("notion_chunks", "page-removed", Arg.Any<CancellationToken>());
        await _store.DidNotReceive().DeletePageAsync("notion_chunks", "page-kept", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RunAsync_PageIds_FetchesEachPageDirectly_UsingContentOnly()
    {
        SetupDefaultVectorStoreMocks();
        _notion.GetPageAsync("p1", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new NotionPage("p1", "Tree Page", DateTimeOffset.UtcNow)));
        _notion.GetPageContentAsync("p1", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<NotionBlock>>(
                [new NotionBlock("b1", "paragraph", "some tree page content here", false)]));
        _embedding.EmbedAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new float[] { 0.1f }));

        await CreateSut().RunAsync([], ["p1"]);

        await _notion.Received(1).GetPageAsync("p1", Arg.Any<CancellationToken>());
        await _notion.Received(1).GetPageContentAsync("p1", Arg.Any<CancellationToken>());
        await _notion.DidNotReceive().GetAllBlocksAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
        await _store.Received(1).UpsertAsync("notion_chunks", Arg.Any<IReadOnlyList<VectorPoint>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RunAsync_PageIds_DoesNotCrawlDescendants()
    {
        SetupDefaultVectorStoreMocks();
        _notion.GetPageAsync("p1", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new NotionPage("p1", "Tree Page", DateTimeOffset.UtcNow)));
        _notion.GetPageContentAsync("p1", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<NotionBlock>>([]));

        await CreateSut().RunAsync([], ["p1"]);

        await _notion.DidNotReceive().GetPageTreeAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RunAsync_MultipleChunks_EmbedsAllAndPreservesChunkOrder()
    {
        SetupDefaultVectorStoreMocks();
        _notion.QueryDatabaseAsync("db-1", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<NotionPage>>(
                [new NotionPage("p1", "Long Page", DateTimeOffset.UtcNow)]));
        _notion.GetAllBlocksAsync("p1", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<NotionBlock>>(
                [new NotionBlock("b1", "paragraph",
                    "one two three four five six seven eight nine ten eleven twelve thirteen fourteen", false)]));
        _embedding.EmbedAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(ci => Task.FromResult(new float[] { ci.Arg<string>().Length }));

        IReadOnlyList<VectorPoint>? capturedPoints = null;
        await _store.UpsertAsync(Arg.Any<string>(), Arg.Do<IReadOnlyList<VectorPoint>>(pts => capturedPoints = pts), Arg.Any<CancellationToken>());

        await CreateSut().RunAsync(["db-1"], []);

        capturedPoints.Should().NotBeNull();
        capturedPoints!.Count.Should().BeGreaterThan(1);
        capturedPoints.Select(p => p.Metadata.ChunkIndex).Should().BeInAscendingOrder();
        for (var i = 0; i < capturedPoints.Count; i++)
            capturedPoints[i].Metadata.ChunkIndex.Should().Be(i);
    }
}
