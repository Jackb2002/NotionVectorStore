using NotionVectorStore.Core.Clients;
using NotionVectorStore.Core.Interfaces;
using NotionVectorStore.McpServer.Tools;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddHttpClient<IEmbeddingClient, OllamaEmbeddingClient>(client =>
{
    client.BaseAddress = new Uri(builder.Configuration["OLLAMA_BASE_URL"] ?? "http://host.docker.internal:11434");
});

builder.Services.AddHttpClient<IVectorStore, QdrantVectorStore>(client =>
{
    client.BaseAddress = new Uri(builder.Configuration["QDRANT_URL"] ?? "http://qdrant:6333");
});

builder.Services
    .AddMcpServer()
    .WithHttpTransport(options => options.Stateless = true)
    .WithTools<SearchNotionTool>();

var app = builder.Build();
app.MapMcp("/mcp");
app.Run();
