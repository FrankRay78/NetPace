using System.Net;

namespace NetPace.Core.Tests;

/// <summary>
/// Answers every request with the same body, and records how often it was asked and whether it has
/// been disposed.
/// </summary>
internal sealed class DisposalTrackingHandler(string body = "test=test\n") : HttpMessageHandler
{
    public bool IsDisposed { get; private set; }

    public int RequestCount { get; private set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        RequestCount++;

        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(body),
            RequestMessage = request
        });
    }

    protected override void Dispose(bool disposing)
    {
        IsDisposed = true;
        base.Dispose(disposing);
    }
}
