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
                  "last_edited_time": "2026-05-01T12:00:00.000Z",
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
        pages[0].LastEditedTime.Should().Be(DateTimeOffset.Parse("2026-05-01T12:00:00.000Z"));
    }

    [Fact]
    public async Task QueryDatabaseAsync_PaginatesUntilNoMore()
    {
        var page1 = """
            {
              "results": [{"id":"p1","last_edited_time":"2026-05-01T12:00:00.000Z","properties":{"Name":{"title":[{"plain_text":"First"}]}}}],
              "has_more": true,
              "next_cursor": "cursor-xyz"
            }
            """;
        var page2 = """
            {
              "results": [{"id":"p2","last_edited_time":"2026-05-01T12:00:00.000Z","properties":{"Name":{"title":[{"plain_text":"Second"}]}}}],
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

    [Fact]
    public async Task GetPageAsync_ReturnsPageWithTitleAndLastEditedTime()
    {
        var json = """
            {
              "id": "page-abc",
              "last_edited_time": "2026-05-01T12:00:00.000Z",
              "properties": {
                "Name": { "title": [{"plain_text": "My Page"}] }
              }
            }
            """;
        var handler = new FakeHttpMessageHandler(json);
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://api.notion.com") };
        var client = new NotionApiClient(httpClient);

        var page = await client.GetPageAsync("page-abc");

        page.Id.Should().Be("page-abc");
        page.Title.Should().Be("My Page");
        page.LastEditedTime.Should().Be(DateTimeOffset.Parse("2026-05-01T12:00:00.000Z"));
    }

    [Fact]
    public async Task GetPageTreeAsync_ReturnsRootAndAllDescendants_WithParentIds()
    {
        var rootPageJson = """
            {
              "id": "root-id",
              "last_edited_time": "2026-05-01T10:00:00.000Z",
              "properties": {
                "title": { "title": [{"plain_text": "The Wiki"}] }
              }
            }
            """;
        var rootChildrenJson = """
            {
              "results": [
                {
                  "id": "child-id",
                  "type": "child_page",
                  "has_children": true,
                  "child_page": { "title": "Child Page" }
                }
              ],
              "has_more": false,
              "next_cursor": null
            }
            """;
        var childPageJson = """
            {
              "id": "child-id",
              "last_edited_time": "2026-05-02T10:00:00.000Z",
              "properties": {
                "title": { "title": [{"plain_text": "Child Page"}] }
              }
            }
            """;
        var childChildrenJson = """
            {
              "results": [
                {
                  "id": "grandchild-id",
                  "type": "child_page",
                  "has_children": false,
                  "child_page": { "title": "Grandchild Page" }
                }
              ],
              "has_more": false,
              "next_cursor": null
            }
            """;
        var grandchildPageJson = """
            {
              "id": "grandchild-id",
              "last_edited_time": "2026-05-03T10:00:00.000Z",
              "properties": {
                "title": { "title": [{"plain_text": "Grandchild Page"}] }
              }
            }
            """;
        var grandchildChildrenJson = """
            {
              "results": [],
              "has_more": false,
              "next_cursor": null
            }
            """;
        var bodies = new List<string>();
        var handler = new SequencedFakeHandler(
            new[]
            {
                new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(rootPageJson, System.Text.Encoding.UTF8, "application/json") },
                new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(rootChildrenJson, System.Text.Encoding.UTF8, "application/json") },
                new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(childPageJson, System.Text.Encoding.UTF8, "application/json") },
                new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(childChildrenJson, System.Text.Encoding.UTF8, "application/json") },
                new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(grandchildPageJson, System.Text.Encoding.UTF8, "application/json") },
                new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(grandchildChildrenJson, System.Text.Encoding.UTF8, "application/json") },
            }, bodies);
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://api.notion.com") };
        var client = new NotionApiClient(httpClient);

        var nodes = await client.GetPageTreeAsync("root-id");

        nodes.Should().HaveCount(3);
        nodes[0].Id.Should().Be("root-id");
        nodes[0].Title.Should().Be("The Wiki");
        nodes[0].ParentId.Should().BeNull();
        nodes[0].Checked.Should().BeTrue();
        nodes[1].Id.Should().Be("child-id");
        nodes[1].Title.Should().Be("Child Page");
        nodes[1].ParentId.Should().Be("root-id");
        nodes[2].Id.Should().Be("grandchild-id");
        nodes[2].Title.Should().Be("Grandchild Page");
        nodes[2].ParentId.Should().Be("child-id");
    }

    [Fact]
    public async Task GetPageContentAsync_DoesNotRecurseIntoChildPages()
    {
        var json = """
            {
              "results": [
                {
                  "id": "para-block",
                  "type": "paragraph",
                  "has_children": false,
                  "paragraph": { "rich_text": [{"plain_text": "Some text"}] }
                },
                {
                  "id": "subpage-id",
                  "type": "child_page",
                  "has_children": true,
                  "child_page": { "title": "Sub Page" }
                }
              ],
              "has_more": false,
              "next_cursor": null
            }
            """;
        var handler = new FakeHttpMessageHandler(json);
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://api.notion.com") };
        var client = new NotionApiClient(httpClient);

        var blocks = await client.GetPageContentAsync("page-1");

        blocks.Should().HaveCount(2);
        blocks[0].Text.Should().Be("Some text");
        blocks[1].Text.Should().BeEmpty();
        // only one HTTP call — did NOT recurse into the child_page
        handler.RequestCount.Should().Be(1);
    }
}
