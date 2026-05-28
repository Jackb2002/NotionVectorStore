namespace NotionVectorStore.Core.Tests.Helpers;

public sealed class SequencedFakeHandler(IReadOnlyList<HttpResponseMessage> responses, List<string> capturedBodies) : HttpMessageHandler
{
    private int _index;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
        capturedBodies.Add(body);
        if (_index >= responses.Count)
            throw new InvalidOperationException($"Unexpected request #{_index + 1} — only {responses.Count} response(s) configured.");
        return responses[_index++];
    }
}
