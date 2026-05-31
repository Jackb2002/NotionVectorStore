using System.Net;
using System.Text.Json;
using FluentAssertions;
using NotionVectorStore.Core.Clients;
using NotionVectorStore.Core.Models;
using NotionVectorStore.Core.Tests.Helpers;

namespace NotionVectorStore.Core.Tests.Clients;

public class QdrantVectorStoreTests
{
    private static HttpClient MakeClient(string responseBody, HttpStatusCode statusCode = HttpStatusCode.OK)
    {
        var handler = new FakeHttpMessageHandler(responseBody, statusCode);
        return new HttpClient(handler) { BaseAddress = new Uri("http://localhost:6333") };
    }

    [Fact]
    public async Task EnsureCollectionAsync_CollectionExists_DoesNotPut()
    {
        // Qdrant returns 200 for GET /collections/{name} when it exists
        var handler = new FakeHttpMessageHandler("""{"result":{"name":"notion_chunks"}}""");
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("http://localhost:6333") };
        var store = new QdrantVectorStore(httpClient);

        await store.EnsureCollectionAsync("notion_chunks", 768);

        // Only one request (the GET check) should have been made
        handler.RequestCount.Should().Be(1);
    }

    [Fact]
    public async Task EnsureCollectionAsync_CollectionMissing_PutsCollection()
    {
        var requestBodies = new List<string>();
        var handler = new SequencedFakeHandler(new[]
        {
            new HttpResponseMessage(HttpStatusCode.NotFound),
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json")
            }
        }, requestBodies);
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("http://localhost:6333") };
        var store = new QdrantVectorStore(httpClient);

        await store.EnsureCollectionAsync("notion_chunks", 768);

        requestBodies.Should().HaveCount(2);
        var putBody = JsonDocument.Parse(requestBodies[1]);
        putBody.RootElement.GetProperty("vectors").GetProperty("size").GetInt32().Should().Be(768);
        putBody.RootElement.GetProperty("vectors").GetProperty("distance").GetString().Should().Be("Cosine");
    }

    [Fact]
    public async Task UpsertAsync_SendsCorrectPayload()
    {
        var requestBodies = new List<string>();
        var handler = new SequencedFakeHandler(new[]
        {
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"result":{"operation_id":1,"status":"completed"}}""",
                    System.Text.Encoding.UTF8, "application/json")
            }
        }, requestBodies);
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("http://localhost:6333") };
        var store = new QdrantVectorStore(httpClient);

        var id = Guid.NewGuid();
        var meta = new ChunkMetadata("pid", "My Page", 0, "chunk text", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);
        var point = new VectorPoint(id, new float[] { 0.1f, 0.2f }, meta);

        await store.UpsertAsync("notion_chunks", new[] { point });

        var doc = JsonDocument.Parse(requestBodies[0]);
        var firstPoint = doc.RootElement.GetProperty("points")[0];
        firstPoint.GetProperty("id").GetString().Should().Be(id.ToString());
        firstPoint.GetProperty("payload").GetProperty("page_id").GetString().Should().Be("pid");
        firstPoint.GetProperty("payload").GetProperty("text").GetString().Should().Be("chunk text");
    }

    [Fact]
    public async Task UpsertAsync_PayloadIncludesPageLastEdited()
    {
        var requestBodies = new List<string>();
        var handler = new SequencedFakeHandler(new[]
        {
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"result":{"operation_id":1,"status":"completed"}}""",
                    System.Text.Encoding.UTF8, "application/json")
            }
        }, requestBodies);
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("http://localhost:6333") };
        var store = new QdrantVectorStore(httpClient);

        var lastEdited = new DateTimeOffset(2026, 5, 1, 12, 0, 0, TimeSpan.Zero);
        var meta = new ChunkMetadata("pid", "My Page", 0, "text", DateTimeOffset.UtcNow, lastEdited);
        var point = new VectorPoint(Guid.NewGuid(), new float[] { 0.1f }, meta);

        await store.UpsertAsync("notion_chunks", new[] { point });

        var doc = JsonDocument.Parse(requestBodies[0]);
        var payload = doc.RootElement.GetProperty("points")[0].GetProperty("payload");
        payload.GetProperty("page_last_edited").GetString()
            .Should().Be(lastEdited.ToString("O"));
    }

    [Fact]
    public async Task SearchAsync_MapsResponseToSearchResults()
    {
        var json = """
            {
              "result": [
                {
                  "id": "00000000-0000-0000-0000-000000000001",
                  "score": 0.91,
                  "payload": {
                    "page_title": "Engineering Runbook",
                    "page_id": "abc123",
                    "text": "relevant chunk",
                    "chunk_index": 0,
                    "last_synced": "2026-05-28T10:00:00Z"
                  }
                }
              ]
            }
            """;
        var store = new QdrantVectorStore(MakeClient(json));

        var results = await store.SearchAsync("notion_chunks", new float[] { 0.1f }, 5);

        results.Should().ContainSingle();
        results[0].PageTitle.Should().Be("Engineering Runbook");
        results[0].PageId.Should().Be("abc123");
        results[0].Text.Should().Be("relevant chunk");
        results[0].Score.Should().BeApproximately(0.91, 0.001);
    }

    [Fact]
    public async Task GetPageLastEditedAsync_ReturnsStoredTime_WhenPageExists()
    {
        var scrollJson = """
            {
              "result": {
                "points": [
                  {
                    "id": "00000000-0000-0000-0000-000000000001",
                    "payload": {
                      "page_id": "page-1",
                      "page_last_edited": "2026-05-01T12:00:00.0000000+00:00"
                    }
                  }
                ],
                "next_page_offset": null
              }
            }
            """;
        var requestBodies = new List<string>();
        var handler = new SequencedFakeHandler(new[]
        {
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(scrollJson, System.Text.Encoding.UTF8, "application/json")
            }
        }, requestBodies);
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("http://localhost:6333") };
        var store = new QdrantVectorStore(httpClient);

        var result = await store.GetPageLastEditedAsync("notion_chunks", "page-1");

        result.Should().Be(new DateTimeOffset(2026, 5, 1, 12, 0, 0, TimeSpan.Zero));
        var body = JsonDocument.Parse(requestBodies[0]);
        body.RootElement.GetProperty("filter").GetProperty("must")[0]
            .GetProperty("match").GetProperty("value").GetString().Should().Be("page-1");
    }

    [Fact]
    public async Task GetPageLastEditedAsync_ReturnsNull_WhenPageNotFound()
    {
        var scrollJson = """
            {
              "result": {
                "points": [],
                "next_page_offset": null
              }
            }
            """;
        var store = new QdrantVectorStore(MakeClient(scrollJson));

        var result = await store.GetPageLastEditedAsync("notion_chunks", "missing-page");

        result.Should().BeNull();
    }

    [Fact]
    public async Task GetIndexedPageIdsAsync_ReturnsAllUniquePageIds_AcrossPages()
    {
        // First scroll page: two chunks for page-A, one for page-B, with a next_page_offset
        var page1Json = """
            {
              "result": {
                "points": [
                  { "id": "id-1", "payload": { "page_id": "page-A" } },
                  { "id": "id-2", "payload": { "page_id": "page-A" } },
                  { "id": "id-3", "payload": { "page_id": "page-B" } }
                ],
                "next_page_offset": "id-3"
              }
            }
            """;
        // Second scroll page: one chunk for page-C, no more pages
        var page2Json = """
            {
              "result": {
                "points": [
                  { "id": "id-4", "payload": { "page_id": "page-C" } }
                ],
                "next_page_offset": null
              }
            }
            """;
        var requestBodies = new List<string>();
        var handler = new SequencedFakeHandler(new[]
        {
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(page1Json, System.Text.Encoding.UTF8, "application/json")
            },
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(page2Json, System.Text.Encoding.UTF8, "application/json")
            }
        }, requestBodies);
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("http://localhost:6333") };
        var store = new QdrantVectorStore(httpClient);

        var ids = await store.GetIndexedPageIdsAsync("notion_chunks");

        ids.Should().BeEquivalentTo(new[] { "page-A", "page-B", "page-C" });
        requestBodies.Should().HaveCount(2);
        // Second request should include the offset from the first response
        var body2 = JsonDocument.Parse(requestBodies[1]);
        body2.RootElement.GetProperty("offset").GetString().Should().Be("id-3");
    }

    [Fact]
    public async Task DeletePageAsync_SendsFilterForPageId()
    {
        var requestBodies = new List<string>();
        var handler = new SequencedFakeHandler(new[]
        {
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"result":{"operation_id":2,"status":"completed"}}""",
                    System.Text.Encoding.UTF8, "application/json")
            }
        }, requestBodies);
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("http://localhost:6333") };
        var store = new QdrantVectorStore(httpClient);

        await store.DeletePageAsync("notion_chunks", "page-to-delete");

        var body = JsonDocument.Parse(requestBodies[0]);
        body.RootElement.GetProperty("filter").GetProperty("must")[0]
            .GetProperty("match").GetProperty("value").GetString().Should().Be("page-to-delete");
    }

    [Fact]
    public async Task GetChunkCountAsync_ReturnsVectorsCountFromCollectionInfo()
    {
        var json = """{"result":{"status":"green","vectors_count":42,"points_count":42},"status":"ok","time":0.001}""";
        var store = new QdrantVectorStore(MakeClient(json));

        var result = await store.GetChunkCountAsync("notion_chunks");

        result.Should().Be(42);
    }

    [Fact]
    public async Task GetChunkCountAsync_ReturnsZero_WhenCollectionNotFound()
    {
        var store = new QdrantVectorStore(MakeClient("{}", HttpStatusCode.NotFound));

        var result = await store.GetChunkCountAsync("missing_collection");

        result.Should().Be(0);
    }
}
