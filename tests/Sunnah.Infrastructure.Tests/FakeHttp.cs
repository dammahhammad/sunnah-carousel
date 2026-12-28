using System.Net;
using System.Text;

namespace Sunnah.Infrastructure.Tests;

/// <summary>Answers each request with the next reply and records the addresses called.</summary>
internal sealed class FakeHttp(params (HttpStatusCode Status, string Body)[] replies) : HttpMessageHandler
{
    private readonly Queue<(HttpStatusCode Status, string Body)> _replies = new(replies);

    public List<string> Urls { get; } = [];

    public HttpClient Client => new(this) { BaseAddress = new Uri("https://api.test/v1/") };

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Urls.Add(request.RequestUri!.AbsoluteUri);
        if (_replies.Count == 0) throw new HttpRequestException("no network");
        var (status, body) = _replies.Dequeue();
        return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
    }
}
