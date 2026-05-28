namespace NotionVectorStore.Ingest;

public abstract class IngestPipelineBase
{
    public abstract Task RunAsync(IEnumerable<string> databaseIds, CancellationToken cancellationToken = default);
}
