using System.Net;
using System.Text;

namespace TroubleCouple.Api.IntegrationTests;

/// <summary>Stands in for api.twitch.tv and id.twitch.tv. Routes are "METHOD host/path" without the query.</summary>
public sealed class TwitchHttpStub : HttpMessageHandler
{
    private readonly Dictionary<string, Queue<(HttpStatusCode Status, string Json)>> _routes = [];
    private readonly HashSet<string> _answered = [];

    public List<(string Route, string Query, string? Body)> Calls { get; } = [];

    /// <summary>Awaited before each answer, with the route; lets a test hold a call open.</summary>
    public Func<string, Task>? BeforeAnswer { get; set; }

    public TwitchHttpStub On(string route, HttpStatusCode status, string json = "{}")
    {
        var queue = _routes.TryGetValue(route, out var existing) ? existing : _routes[route] = new();
        // A repeating last answer that was already used is replaced, so "Twitch is back" works as expected.
        if (queue.Count == 1 && _answered.Contains(route))
        {
            queue.Clear();
        }

        _answered.Remove(route);
        queue.Enqueue((status, json));
        return this;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var route = $"{request.Method} {request.RequestUri!.Host}{request.RequestUri.AbsolutePath}";
        lock (Calls)
        {
            Calls.Add((route, request.RequestUri.Query, null));
        }

        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        lock (Calls)
        {
            Calls[^1] = (route, request.RequestUri.Query, body);
        }

        if (BeforeAnswer is { } before)
        {
            await before(route);
        }

        // The last answer for a route repeats, so a test only queues what changes.
        if (_routes.TryGetValue(route, out var queue) && queue.Count > 0)
        {
            var (status, json) = queue.Count > 1 ? queue.Dequeue() : queue.Peek();
            if (queue.Count == 1)
            {
                _answered.Add(route);
            }

            return new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }

        return new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("""{"message":"no stub for this route"}""", Encoding.UTF8, "application/json") };
    }
}
