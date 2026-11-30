using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using TroubleCouple.Api.IntegrationTests.Discord;
using TroubleCouple.Domain.Community;
using TroubleCouple.Infrastructure.Outbox;
using TroubleCouple.Infrastructure.Persistence;

namespace TroubleCouple.Api.IntegrationTests.Community;

/// <summary>Community events; a Discord event also becomes a Discord scheduled event. Workspace time is Amsterdam (UTC+1 in December).</summary>
[Collection(DatabaseCollection.Name)]
public sealed class CommunityEventsTests(PostgresFixture db) : IAsyncLifetime
{
    private const string ScheduledEvents = "POST discord.com/api/v10/guilds/" + DiscordSeed.GuildId + "/scheduled-events";
    private HubFactory _factory = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        _factory = new HubFactory(db.ConnectionString);
        await CommunitySeed.ResetAsync(_factory);
        _client = await _factory.CreateSignedInClientAsync();
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    private async Task<T> Db<T>(Func<AppDbContext, Task<T>> work)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private Task<HttpResponseMessage> Create(string name, string type, string date, string time) =>
        _client.PostAsJsonAsync("/api/events", new { name, type, date, time });

    [Fact]
    public async Task Creating_a_discord_event_creates_it_on_discord()
    {
        await DiscordSeed.ConnectAsync(_factory);
        _factory.Twitch.On(ScheduledEvents, HttpStatusCode.OK, """{"id":"5555"}""");

        using var response = await Create("Movie night", "discord_event", "2026-12-16", "20:30");

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var created = await response.Content.ReadFromJsonAsync<JsonElement>();
        created.GetProperty("startsAt").GetDateTimeOffset().ShouldBe(new DateTimeOffset(2026, 12, 16, 19, 30, 0, TimeSpan.Zero));
        await _factory.Services.GetRequiredService<OutboxProcessor>().RunOnceAsync(CancellationToken.None);
        _factory.Twitch.Calls.Single(c => c.Route == ScheduledEvents).Body.ShouldBe(
            """{"name":"Movie night","scheduled_start_time":"2026-12-16T19:30:00.000Z","scheduled_end_time":"2026-12-16T21:30:00.000Z","privacy_level":2,"entity_type":3,"entity_metadata":{"location":"TroubleCouple Hub"}}""");
        (await Db(c => c.CommunityEvents.AsNoTracking().SingleAsync())).DiscordScheduledEventId.ShouldBe("5555");
    }

    [Fact]
    public async Task A_stream_event_stays_in_the_hub()
    {
        await DiscordSeed.ConnectAsync(_factory);

        using var response = await Create("Charity stream", "stream_event", "2026-12-20", "18:00");

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await Db(c => c.OutboxMessages.CountAsync(o => o.Type == "discord.event.create"))).ShouldBe(0);
    }

    [Fact]
    public async Task An_event_in_the_past_is_refused()
    {
        using var past = await Create("Too late", "stream_event", "2026-11-28", "14:00"); // 13:00 UTC, before the clock
        using var noName = await Create(" ", "stream_event", "2026-12-20", "18:00");
        using var badDate = await Create("Odd", "stream_event", "20-12-2026", "18:00");

        past.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await past.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").GetProperty("time")[0].GetString().ShouldBe("Pick a time in the future");
        (await noName.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").GetProperty("name")[0].GetString().ShouldBe("Name the event");
        badDate.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Upcoming_events_are_ordered()
    {
        await Db(c =>
        {
            var now = _factory.Clock.GetUtcNow();
            c.CommunityEvents.Add(CommunityEvent.Create("Later", CommunityEventTypes.StreamEvent, now.AddDays(9), null, now));
            c.CommunityEvents.Add(CommunityEvent.Create("Soon", CommunityEventTypes.GamingSession, now.AddDays(1), null, now));
            c.CommunityEvents.Add(CommunityEvent.Create("Past", CommunityEventTypes.StreamEvent, now.AddHours(1), null, now.AddDays(-5)));
            return c.SaveChangesAsync();
        });
        _factory.Clock.Advance(TimeSpan.FromHours(2));

        using var response = await _client.GetAsync("/api/events");

        var events = await response.Content.ReadFromJsonAsync<JsonElement>();
        events.EnumerateArray().Select(e => e.GetProperty("name").GetString()).ShouldBe(["Soon", "Later"]);
        events[0].GetProperty("type").GetString().ShouldBe("gaming_session");
    }
}
