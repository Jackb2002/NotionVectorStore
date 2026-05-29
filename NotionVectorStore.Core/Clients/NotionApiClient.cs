using System.Net.Http.Json;
using System.Net;
using System.Text.Json.Serialization;
using NotionVectorStore.Core.Interfaces;
using NotionVectorStore.Core.Models;

namespace NotionVectorStore.Core.Clients;

public class NotionApiClient(HttpClient httpClient) : INotionClient
{
    private static readonly HttpStatusCode[] RetryStatusCodes =
        [HttpStatusCode.TooManyRequests, HttpStatusCode.ServiceUnavailable, HttpStatusCode.GatewayTimeout];

    private static async Task<HttpResponseMessage> SendWithRetryAsync(
        Func<Task<HttpResponseMessage>> send, CancellationToken cancellationToken, int maxRetries = 3)
    {
        var delay = TimeSpan.FromSeconds(1);
        for (var attempt = 0; ; attempt++)
        {
            var response = await send();
            if (response.IsSuccessStatusCode || attempt >= maxRetries || !RetryStatusCodes.Contains(response.StatusCode))
            {
                response.EnsureSuccessStatusCode();
                return response;
            }

            var retryAfter = response.Headers.RetryAfter?.Delta ?? delay;
            await Task.Delay(retryAfter, cancellationToken);
            delay *= 2;
        }
    }

    public async Task<IReadOnlyList<NotionPage>> QueryDatabaseAsync(string databaseId, CancellationToken cancellationToken = default)
    {
        var pages = new List<NotionPage>();
        string? cursor = null;
        var hasMore = true;

        while (hasMore)
        {
            object body = cursor is null ? new { } : new { start_cursor = cursor };
            var response = await SendWithRetryAsync(
                () => httpClient.PostAsJsonAsync($"/v1/databases/{databaseId}/query", body, cancellationToken),
                cancellationToken);

            var result = await response.Content.ReadFromJsonAsync<NotionQueryResponse>(cancellationToken: cancellationToken)
                ?? throw new InvalidOperationException("Null response from Notion");

            foreach (var page in result.Results)
                pages.Add(new NotionPage(page.Id, ExtractTitle(page), page.LastEditedTime));

            hasMore = result.HasMore;
            cursor = result.NextCursor;
        }

        return pages;
    }

    public async Task<IReadOnlyList<NotionBlock>> GetAllBlocksAsync(string pageId, CancellationToken cancellationToken = default)
    {
        var blocks = new List<NotionBlock>();
        await FetchBlocksRecursiveAsync(pageId, blocks, cancellationToken, followChildPages: true);
        return blocks;
    }

    public async Task<IReadOnlyList<NotionBlock>> GetPageContentAsync(string pageId, CancellationToken cancellationToken = default)
    {
        var blocks = new List<NotionBlock>();
        await FetchBlocksRecursiveAsync(pageId, blocks, cancellationToken, followChildPages: false);
        return blocks;
    }

    public async Task<IReadOnlyList<NotionPage>> GetDescendantPagesAsync(string pageId, CancellationToken cancellationToken = default)
    {
        var rootResponse = await SendWithRetryAsync(
            () => httpClient.GetAsync($"/v1/pages/{pageId}", cancellationToken),
            cancellationToken);
        var rootPage = await rootResponse.Content.ReadFromJsonAsync<NotionPageResult>(cancellationToken: cancellationToken)
            ?? throw new InvalidOperationException("Null page response from Notion");

        var pages = new List<NotionPage> { new NotionPage(pageId, ExtractTitle(rootPage), rootPage.LastEditedTime) };
        await CollectDescendantPagesAsync(pageId, pages, cancellationToken);
        return pages;
    }

    private async Task CollectDescendantPagesAsync(string blockId, List<NotionPage> pages, CancellationToken cancellationToken)
    {
        string? cursor = null;
        var hasMore = true;

        while (hasMore)
        {
            var url = cursor is null
                ? $"/v1/blocks/{blockId}/children"
                : $"/v1/blocks/{blockId}/children?start_cursor={Uri.EscapeDataString(cursor)}";

            var response = await SendWithRetryAsync(
                () => httpClient.GetAsync(url, cancellationToken),
                cancellationToken);

            var result = await response.Content.ReadFromJsonAsync<NotionBlocksResponse>(cancellationToken: cancellationToken)
                ?? throw new InvalidOperationException("Null blocks response from Notion");

            foreach (var block in result.Results)
            {
                if (block.Type == "child_page")
                {
                    var childResponse = await SendWithRetryAsync(
                        () => httpClient.GetAsync($"/v1/pages/{block.Id}", cancellationToken),
                        cancellationToken);
                    var childData = await childResponse.Content.ReadFromJsonAsync<NotionPageResult>(cancellationToken: cancellationToken)
                        ?? throw new InvalidOperationException("Null page response from Notion");
                    pages.Add(new NotionPage(block.Id, ExtractTitle(childData), childData.LastEditedTime));
                    await CollectDescendantPagesAsync(block.Id, pages, cancellationToken);
                }
            }

            hasMore = result.HasMore;
            cursor = result.NextCursor;
        }
    }

    private async Task FetchBlocksRecursiveAsync(string blockId, List<NotionBlock> blocks, CancellationToken cancellationToken, bool followChildPages)
    {
        string? cursor = null;
        var hasMore = true;

        while (hasMore)
        {
            var url = cursor is null
                ? $"/v1/blocks/{blockId}/children"
                : $"/v1/blocks/{blockId}/children?start_cursor={Uri.EscapeDataString(cursor)}";

            var response = await SendWithRetryAsync(
                () => httpClient.GetAsync(url, cancellationToken),
                cancellationToken);

            var result = await response.Content.ReadFromJsonAsync<NotionBlocksResponse>(cancellationToken: cancellationToken)
                ?? throw new InvalidOperationException("Null blocks response from Notion");

            foreach (var block in result.Results)
            {
                blocks.Add(new NotionBlock(block.Id, block.Type, ExtractBlockText(block), block.HasChildren));
                if (block.HasChildren && (followChildPages || block.Type != "child_page"))
                    await FetchBlocksRecursiveAsync(block.Id, blocks, cancellationToken, followChildPages);
            }

            hasMore = result.HasMore;
            cursor = result.NextCursor;
        }
    }

    private static string ExtractTitle(NotionPageResult page)
    {
        foreach (var prop in page.Properties.Values)
            if (prop.Title is { Count: > 0 })
                return string.Concat(prop.Title.Select(t => t.PlainText));
        return page.Id;
    }

    private static string ExtractBlockText(NotionBlockResult block) => block.Type switch
    {
        "paragraph" => GetRichText(block.Paragraph?.RichText),
        "heading_1" => GetRichText(block.Heading1?.RichText),
        "heading_2" => GetRichText(block.Heading2?.RichText),
        "heading_3" => GetRichText(block.Heading3?.RichText),
        "bulleted_list_item" => GetRichText(block.BulletedListItem?.RichText),
        "numbered_list_item" => GetRichText(block.NumberedListItem?.RichText),
        "quote" => GetRichText(block.Quote?.RichText),
        "code" => GetRichText(block.Code?.RichText),
        _ => ""
    };

    private static string GetRichText(List<NotionRichText>? richTexts) =>
        richTexts is null ? "" : string.Concat(richTexts.Select(t => t.PlainText));

    // ─── JSON DTOs ─────────────────────────────────────────────────────────────

    private record NotionQueryResponse(
        [property: JsonPropertyName("results")] List<NotionPageResult> Results,
        [property: JsonPropertyName("has_more")] bool HasMore,
        [property: JsonPropertyName("next_cursor")] string? NextCursor);

    private record NotionPageResult(
        [property: JsonPropertyName("id")] string Id,
        [property: JsonPropertyName("properties")] Dictionary<string, NotionProperty> Properties,
        [property: JsonPropertyName("last_edited_time")] [property: JsonRequired] DateTimeOffset LastEditedTime);

    private record NotionProperty(
        [property: JsonPropertyName("title")] List<NotionRichText>? Title);

    private record NotionBlocksResponse(
        [property: JsonPropertyName("results")] List<NotionBlockResult> Results,
        [property: JsonPropertyName("has_more")] bool HasMore,
        [property: JsonPropertyName("next_cursor")] string? NextCursor);

    private record NotionBlockResult(
        [property: JsonPropertyName("id")] string Id,
        [property: JsonPropertyName("type")] string Type,
        [property: JsonPropertyName("has_children")] bool HasChildren,
        [property: JsonPropertyName("paragraph")] NotionBlockContent? Paragraph = null,
        [property: JsonPropertyName("heading_1")] NotionBlockContent? Heading1 = null,
        [property: JsonPropertyName("heading_2")] NotionBlockContent? Heading2 = null,
        [property: JsonPropertyName("heading_3")] NotionBlockContent? Heading3 = null,
        [property: JsonPropertyName("bulleted_list_item")] NotionBlockContent? BulletedListItem = null,
        [property: JsonPropertyName("numbered_list_item")] NotionBlockContent? NumberedListItem = null,
        [property: JsonPropertyName("quote")] NotionBlockContent? Quote = null,
        [property: JsonPropertyName("code")] NotionBlockContent? Code = null,
        [property: JsonPropertyName("child_page")] NotionChildPageContent? ChildPage = null);

    private record NotionChildPageContent(
        [property: JsonPropertyName("title")] string Title);

    private record NotionBlockContent(
        [property: JsonPropertyName("rich_text")] List<NotionRichText> RichText);

    private record NotionRichText(
        [property: JsonPropertyName("plain_text")] string PlainText);
}
