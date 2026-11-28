using System.Net;
using System.Text;

namespace TroubleCouple.Integrations.Tests.Twitch;

/// <summary>Answers requests from a queue of canned responses and records what was sent.</summary>
public sealed class FakeHttp : HttpMessageHandler
{
    private readonly Queue<Func<HttpRequestMessage, HttpResponseMessage>> _responses = new();

    public List<(HttpRequestMessage Request, string? Body)> Sent { get; } = [];

    public FakeHttp Reply(HttpStatusCode status, string json = "{}")
    {
        _responses.Enqueue(_ => new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") });
        return this;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Sent.Add((request, request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken)));
        return _responses.Count > 0 ? _responses.Dequeue()(request) : new HttpResponseMessage(HttpStatusCode.InternalServerError);
    }
}
