using System.Net;
using System.Text.Json;
using FluentAssertions;
using NotionVectorStore.Core.Clients;
using NotionVectorStore.Core.Tests.Helpers;

namespace NotionVectorStore.Core.Tests.Clients;

public class OllamaEmbeddingClientTests
{
    [Fact]
    public async Task EmbedAsync_ReturnsFloatArray()
    {
        var json = """{"embedding":[0.1,0.2,0.3]}""";
        var handler = new FakeHttpMessageHandler(json);
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("http://localhost:11434") };
        var client = new OllamaEmbeddingClient(httpClient);

        var result = await client.EmbedAsync("hello");

        result.Should().BeEquivalentTo(new float[] { 0.1f, 0.2f, 0.3f }, o => o.WithStrictOrdering());
    }

    [Fact]
    public async Task EmbedAsync_PostsCorrectModel()
    {
        var json = """{"embedding":[0.1]}""";
        var handler = new FakeHttpMessageHandler(json);
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("http://localhost:11434") };
        var client = new OllamaEmbeddingClient(httpClient);

        await client.EmbedAsync("test text");

        var body = await handler.LastRequest!.Content!.ReadAsStringAsync();
        var doc = JsonDocument.Parse(body);
        doc.RootElement.GetProperty("model").GetString().Should().Be("nomic-embed-text");
        doc.RootElement.GetProperty("prompt").GetString().Should().Be("test text");
    }

    [Fact]
    public async Task EmbedAsync_HttpFailure_Throws()
    {
        var handler = new FakeHttpMessageHandler("{}", HttpStatusCode.InternalServerError);
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("http://localhost:11434") };
        var client = new OllamaEmbeddingClient(httpClient);

        var act = async () => await client.EmbedAsync("hello");

        await act.Should().ThrowAsync<HttpRequestException>();
    }
}
