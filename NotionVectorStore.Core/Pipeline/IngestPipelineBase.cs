namespace NotionVectorStore.Core.Pipeline;

public abstract class IngestPipelineBase
{
    public abstract Task RunAsync(IEnumerable<string> databaseIds, IEnumerable<string> pageIds, CancellationToken cancellationToken = default);
}
