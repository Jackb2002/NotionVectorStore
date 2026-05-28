using System.Net;
using FluentAssertions;
using NotionVectorStore.Core.Clients;
using NotionVectorStore.Core.Tests.Helpers;

namespace NotionVectorStore.Core.Tests.Clients;

public class NotionApiClientTests
{
    [Fact]
    public async Task QueryDatabaseAsync_SinglePage_NoMorePages()
    {
        var json = """
            {
              "results": [
                {
                  "id": "page-abc",
                  "properties": {
                    "Name": { "title": [{"plain_text": "My Page"}] }
                  }
                }
              ],
              "has_more": false,
              "next_cursor": null
            }
            """;
        var handler = new FakeHttpMessageHandler(json);
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://api.notion.com") };
        var client = new NotionApiClient(httpClient);

        var pages = await client.QueryDatabaseAsync("db-1");

        pages.Should().ContainSingle();
        pages[0].Id.Should().Be("page-abc");
        pages[0].Title.Should().Be("My Page");
    }

    [Fact]
    public async Task QueryDatabaseAsync_PaginatesUntilNoMore()
    {
        var page1 = """
            {
              "results": [{"id":"p1","properties":{"Name":{"title":[{"plain_text":"First"}]}}}],
              "has_more": true,
              "next_cursor": "cursor-xyz"
            }
            """;
        var page2 = """
            {
              "results": [{"id":"p2","properties":{"Name":{"title":[{"plain_text":"Second"}]}}}],
              "has_more": false,
              "next_cursor": null
            }
            """;
        var bodies = new List<string>();
        var handler = new SequencedFakeHandler(new[]
        {
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(page1, System.Text.Encoding.UTF8, "application/json")
            },
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(page2, System.Text.Encoding.UTF8, "application/json")
            }
        }, bodies);
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://api.notion.com") };
        var client = new NotionApiClient(httpClient);

        var pages = await client.QueryDatabaseAsync("db-1");

        pages.Should().HaveCount(2);
        pages[0].Id.Should().Be("p1");
        pages[1].Id.Should().Be("p2");
    }

    [Fact]
    public async Task GetAllBlocksAsync_ExtractsParagraphText()
    {
        var json = """
            {
              "results": [
                {
                  "id": "block-1",
                  "type": "paragraph",
                  "has_children": false,
                  "paragraph": { "rich_text": [{"plain_text": "Hello world"}] }
                }
              ],
              "has_more": false,
              "next_cursor": null
            }
            """;
        var handler = new FakeHttpMessageHandler(json);
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://api.notion.com") };
        var client = new NotionApiClient(httpClient);

        var blocks = await client.GetAllBlocksAsync("page-1");

        blocks.Should().ContainSingle();
        blocks[0].Text.Should().Be("Hello world");
        blocks[0].Type.Should().Be("paragraph");
    }

    [Fact]
    public async Task GetAllBlocksAsync_RecursivelyFetchesChildren()
    {
        var parentJson = """
            {
              "results": [
                {
                  "id": "parent-block",
                  "type": "paragraph",
                  "has_children": true,
                  "paragraph": { "rich_text": [{"plain_text": "Parent"}] }
                }
              ],
              "has_more": false,
              "next_cursor": null
            }
            """;
        var childJson = """
            {
              "results": [
                {
                  "id": "child-block",
                  "type": "paragraph",
                  "has_children": false,
                  "paragraph": { "rich_text": [{"plain_text": "Child"}] }
                }
              ],
              "has_more": false,
              "next_cursor": null
            }
            """;
        var bodies = new List<string>();
        var handler = new SequencedFakeHandler(new[]
        {
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(parentJson, System.Text.Encoding.UTF8, "application/json")
            },
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(childJson, System.Text.Encoding.UTF8, "application/json")
            }
        }, bodies);
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://api.notion.com") };
        var client = new NotionApiClient(httpClient);

        var blocks = await client.GetAllBlocksAsync("page-1");

        blocks.Should().HaveCount(2);
        blocks[0].Text.Should().Be("Parent");
        blocks[1].Text.Should().Be("Child");
    }

    [Fact]
    public async Task GetAllBlocksAsync_UnknownBlockType_ReturnsEmptyText()
    {
        var json = """
            {
              "results": [
                {
                  "id": "b1",
                  "type": "image",
                  "has_children": false
                }
              ],
              "has_more": false,
              "next_cursor": null
            }
            """;
        var handler = new FakeHttpMessageHandler(json);
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://api.notion.com") };
        var client = new NotionApiClient(httpClient);

        var blocks = await client.GetAllBlocksAsync("page-1");

        blocks.Should().ContainSingle();
        blocks[0].Text.Should().BeEmpty();
    }
}
