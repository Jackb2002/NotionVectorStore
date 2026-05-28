namespace NotionVectorStore.Core.Chunking;

public class TextChunker
{
    private readonly int _chunkSize;
    private readonly int _overlap;

    public TextChunker(int chunkSize = 500, int overlap = 50)
    {
        if (chunkSize <= 0) throw new ArgumentOutOfRangeException(nameof(chunkSize));
        if (overlap < 0 || overlap >= chunkSize) throw new ArgumentOutOfRangeException(nameof(overlap));
        _chunkSize = chunkSize;
        _overlap = overlap;
    }

    public IReadOnlyList<string> Chunk(string text)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return [];
        if (words.Length <= _chunkSize) return [string.Join(" ", words)];

        var chunks = new List<string>();
        var step = _chunkSize - _overlap;
        var start = 0;

        while (start < words.Length)
        {
            var end = Math.Min(start + _chunkSize, words.Length);
            chunks.Add(string.Join(" ", words[start..end]));
            if (end == words.Length) break;
            start += step;
        }

        return chunks;
    }
}
