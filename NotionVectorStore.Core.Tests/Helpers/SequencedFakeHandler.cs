namespace NotionVectorStore.Core.Tests.Helpers;

public sealed class SequencedFakeHandler(IReadOnlyList<HttpResponseMessage> responses, List<string> capturedBodies) : HttpMessageHandler
{
    private int _index;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
        capturedBodies.Add(body);
        return responses[_index++];
    }
}
