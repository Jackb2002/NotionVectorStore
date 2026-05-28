using FluentAssertions;
using NotionVectorStore.Core.Models;

namespace NotionVectorStore.Core.Tests.Models;

public class ModelTests
{
    [Fact]
    public void NotionPage_RoundTrips_Properties()
    {
        var page = new NotionPage("id-1", "My Page", DateTimeOffset.UtcNow);
        page.Id.Should().Be("id-1");
        page.Title.Should().Be("My Page");
    }

    [Fact]
    public void NotionBlock_RoundTrips_Properties()
    {
        var block = new NotionBlock("b1", "paragraph", "Hello world", false);
        block.Id.Should().Be("b1");
        block.Type.Should().Be("paragraph");
        block.Text.Should().Be("Hello world");
        block.HasChildren.Should().BeFalse();
    }

    [Fact]
    public void ChunkMetadata_RoundTrips_Properties()
    {
        var ts = DateTimeOffset.UtcNow;
        var meta = new ChunkMetadata("pid", "Page Title", 2, "chunk text", ts, ts);
        meta.PageId.Should().Be("pid");
        meta.PageTitle.Should().Be("Page Title");
        meta.ChunkIndex.Should().Be(2);
        meta.Text.Should().Be("chunk text");
        meta.LastSynced.Should().Be(ts);
        meta.PageLastEdited.Should().Be(ts);
    }

    [Fact]
    public void SearchResult_RoundTrips_Properties()
    {
        var result = new SearchResult("Engineering Runbook", "abc123", "relevant chunk", 0.91);
        result.PageTitle.Should().Be("Engineering Runbook");
        result.PageId.Should().Be("abc123");
        result.Text.Should().Be("relevant chunk");
        result.Score.Should().Be(0.91);
    }

    [Fact]
    public void VectorPoint_RoundTrips_Properties()
    {
        var id = Guid.NewGuid();
        var vector = new float[] { 0.1f, 0.2f };
        var meta = new ChunkMetadata("p", "T", 0, "t", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);
        var point = new VectorPoint(id, vector, meta);
        point.Id.Should().Be(id);
        point.Vector.Should().BeEquivalentTo(vector);
        point.Metadata.Should().Be(meta);
    }
}
