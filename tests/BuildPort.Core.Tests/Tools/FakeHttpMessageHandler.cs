using System.Net;

namespace BuildPort.Core.Tests.Tools;

/// <summary>Serves canned byte responses by exact URL, and records every URL it was asked for.</summary>
internal sealed class FakeHttpMessageHandler : HttpMessageHandler
{
    private readonly Dictionary<string, byte[]> _responses = new(StringComparer.Ordinal);

    public List<string> RequestedUrls { get; } = [];

    public void SetResponse(string url, byte[] content) => _responses[url] = content;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var url = request.RequestUri!.ToString();
        RequestedUrls.Add(url);

        if (!_responses.TryGetValue(url, out var content))
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }

        var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(content),
        };
        return Task.FromResult(response);
    }
}
