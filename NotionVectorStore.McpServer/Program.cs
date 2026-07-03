using NotionVectorStore.Core.Chunking;
using NotionVectorStore.Core.Clients;
using NotionVectorStore.Core.Interfaces;
using NotionVectorStore.Core.Pipeline;
using NotionVectorStore.McpServer.Components;
using NotionVectorStore.McpServer.Services;
using NotionVectorStore.McpServer.Tools;

var builder = WebApplication.CreateBuilder(args);

builder.Logging.AddFilter("System.Net.Http.HttpClient", LogLevel.Warning);

// Notion API (required for sync)
builder.Services.AddHttpClient<INotionClient, NotionApiClient>(client =>
{
    client.BaseAddress = new Uri("https://api.notion.com");
    var token = builder.Configuration["NOTION_TOKEN"]
        ?? throw new InvalidOperationException("NOTION_TOKEN is required");
    client.DefaultRequestHeaders.Add("Authorization", $"Bearer {token}");
    client.DefaultRequestHeaders.Add("Notion-Version", "2022-06-28");
});

// Ollama (embeddings)
builder.Services.AddHttpClient<IEmbeddingClient, OllamaEmbeddingClient>(client =>
{
    client.BaseAddress = new Uri(builder.Configuration["OLLAMA_BASE_URL"] ?? "http://host.docker.internal:11434");
});

// Qdrant (vector store)
builder.Services.AddHttpClient<IVectorStore, QdrantVectorStore>(client =>
{
    client.BaseAddress = new Uri(builder.Configuration["QDRANT_URL"] ?? "http://qdrant:6333");
});

// Named Ollama client for WikiStatsService health checks
builder.Services.AddHttpClient<WikiStatsService>(client =>
{
    client.BaseAddress = new Uri(builder.Configuration["OLLAMA_BASE_URL"] ?? "http://host.docker.internal:11434");
});

// IngestPipeline (Transient — resolved per sync run via IServiceProvider scope in SyncService)
builder.Services.AddSingleton(_ =>
{
    var chunkSize = builder.Configuration.GetValue("CHUNK_SIZE", 200);
    var overlap = builder.Configuration.GetValue("CHUNK_OVERLAP", 20);
    return new TextChunker(chunkSize, overlap);
});
builder.Services.AddTransient<IngestPipelineBase, IngestPipeline>();

// UI services
builder.Services.AddSingleton<ISettingsService, SettingsService>();
builder.Services.AddSingleton<IPageTreeService, PageTreeService>();
builder.Services.AddScoped<WikiSearchService>();
// WikiStatsService is registered via AddHttpClient<WikiStatsService> above (typed client, Transient)
builder.Services.AddSingleton<SyncService>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<SyncService>());

// MCP
builder.Services
    .AddMcpServer()
    .WithHttpTransport(options => options.Stateless = true)
    .WithTools<SearchNotionTool>();

// Blazor Server
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

var app = builder.Build();

app.MapStaticAssets();
app.UseAntiforgery();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.MapMcp("/mcp");

app.Run();
