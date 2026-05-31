using NotionVectorStore.Core.Chunking;
using NotionVectorStore.Core.Clients;
using NotionVectorStore.Core.Interfaces;
using NotionVectorStore.Core.Pipeline;
using NotionVectorStore.Ingest;

var builder = Host.CreateApplicationBuilder(args);

builder.Logging.AddFilter("System.Net.Http.HttpClient", LogLevel.Warning);

builder.Services.AddHttpClient<INotionClient, NotionApiClient>(client =>
{
    client.BaseAddress = new Uri("https://api.notion.com");
    var token = builder.Configuration["NOTION_TOKEN"]
        ?? throw new InvalidOperationException("NOTION_TOKEN is required");
    client.DefaultRequestHeaders.Add("Authorization", $"Bearer {token}");
    client.DefaultRequestHeaders.Add("Notion-Version", "2022-06-28");
});

builder.Services.AddHttpClient<IEmbeddingClient, OllamaEmbeddingClient>(client =>
{
    client.BaseAddress = new Uri(builder.Configuration["OLLAMA_BASE_URL"] ?? "http://host.docker.internal:11434");
});

builder.Services.AddHttpClient<IVectorStore, QdrantVectorStore>(client =>
{
    client.BaseAddress = new Uri(builder.Configuration["QDRANT_URL"] ?? "http://qdrant:6333");
});

builder.Services.AddSingleton(_ =>
{
    var chunkSize = builder.Configuration.GetValue<int>("CHUNK_SIZE", 500);
    var overlap = builder.Configuration.GetValue<int>("CHUNK_OVERLAP", 50);
    return new TextChunker(chunkSize, overlap);
});

builder.Services.AddTransient<IngestPipelineBase, IngestPipeline>();
builder.Services.AddHostedService<Worker>();

await builder.Build().RunAsync();
