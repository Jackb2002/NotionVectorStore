using FluentAssertions;
using NotionVectorStore.Core.Chunking;

namespace NotionVectorStore.Core.Tests.Chunking;

public class TextChunkerTests
{
    [Fact]
    public void EmptyString_ReturnsNoChunks()
    {
        var chunker = new TextChunker(chunkSize: 5, overlap: 1);
        chunker.Chunk("").Should().BeEmpty();
    }

    [Fact]
    public void WhitespaceOnly_ReturnsNoChunks()
    {
        var chunker = new TextChunker(chunkSize: 5, overlap: 1);
        chunker.Chunk("   ").Should().BeEmpty();
    }

    [Fact]
    public void TextShorterThanChunkSize_ReturnsSingleChunk()
    {
        var chunker = new TextChunker(chunkSize: 10, overlap: 2);
        var result = chunker.Chunk("one two three");
        result.Should().ContainSingle().Which.Should().Be("one two three");
    }

    [Fact]
    public void TextExactlyChunkSize_ReturnsSingleChunk()
    {
        var chunker = new TextChunker(chunkSize: 3, overlap: 1);
        var result = chunker.Chunk("one two three");
        result.Should().ContainSingle().Which.Should().Be("one two three");
    }

    [Fact]
    public void TextLongerThanChunkSize_SplitsWithOverlap()
    {
        // 6 words, chunkSize=4, overlap=1 → step=3
        // chunk0: words[0..3] = "a b c d"
        // chunk1: words[3..6] = "d e f"
        var chunker = new TextChunker(chunkSize: 4, overlap: 1);
        var result = chunker.Chunk("a b c d e f");
        result.Should().HaveCount(2);
        result[0].Should().Be("a b c d");
        result[1].Should().Be("d e f");
    }

    [Fact]
    public void OverlapPreservesWordBoundary()
    {
        // 8 words, chunkSize=3, overlap=1 → step=2
        // chunk0: "w1 w2 w3"
        // chunk1: "w3 w4 w5"
        // chunk2: "w5 w6 w7"
        // chunk3: "w7 w8" (final, partial)
        var chunker = new TextChunker(chunkSize: 3, overlap: 1);
        var result = chunker.Chunk("w1 w2 w3 w4 w5 w6 w7 w8");
        result.Should().HaveCount(4);
        result[0].Should().Be("w1 w2 w3");
        result[1].Should().Be("w3 w4 w5");
        result[2].Should().Be("w5 w6 w7");
        result[3].Should().Be("w7 w8");
    }

    [Fact]
    public void InvalidChunkSize_Throws()
    {
        var act = () => new TextChunker(chunkSize: 0, overlap: 0);
        act.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("chunkSize");
    }

    [Fact]
    public void NegativeOverlap_Throws()
    {
        var act = () => new TextChunker(chunkSize: 5, overlap: -1);
        act.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("overlap");
    }

    [Fact]
    public void OverlapEqualToChunkSize_Throws()
    {
        var act = () => new TextChunker(chunkSize: 5, overlap: 5);
        act.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("overlap");
    }
}
