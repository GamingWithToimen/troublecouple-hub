using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using TroubleCouple.Infrastructure.Persistence;

namespace TroubleCouple.Api.IntegrationTests;

[Collection(DatabaseCollection.Name)]
public sealed class MeEndpointsTests(PostgresFixture db) : IAsyncLifetime
{
    private HubFactory _factory = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        _factory = new HubFactory(db.ConnectionString);
        _ = _factory.Server;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.ExecuteSqlRawAsync(
                "TRUNCATE audit_log, integrations, notification_preferences, user_preferences, user_roles, user_logins, users CASCADE");
        }

        _client = await _factory.CreateSignedInClientAsync();
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    private static async Task<JsonElement> Json(HttpResponseMessage response) => (await response.Content.ReadFromJsonAsync<JsonElement>())!;

    [Fact]
    public async Task Profile_starts_from_twitch_and_can_be_updated()
    {
        var profile = await Json(await _client.GetAsync(new Uri("/api/me/profile", UriKind.Relative)));
        profile.GetProperty("displayName").GetString().ShouldBe("TroubleCouple");
        profile.GetProperty("twitchLogin").GetString().ShouldBe("troublecouple");
        profile.GetProperty("timeZone").GetString().ShouldBe("Europe/Amsterdam");

        var update = await _client.PutAsJsonAsync("/api/me/profile", new { displayName = "Trouble", bio = "Co-op chaos.", language = "en", timeZone = "Europe/London", pronouns = "they/them" });
        update.StatusCode.ShouldBe(HttpStatusCode.OK);

        var saved = await Json(await _client.GetAsync(new Uri("/api/me/profile", UriKind.Relative)));
        saved.GetProperty("displayName").GetString().ShouldBe("Trouble");
        saved.GetProperty("bio").GetString().ShouldBe("Co-op chaos.");
        saved.GetProperty("timeZone").GetString().ShouldBe("Europe/London");
        saved.GetProperty("pronouns").GetString().ShouldBe("they/them");
    }

    [Fact]
    public async Task Invalid_profiles_return_field_errors_with_the_prototype_messages()
    {
        var response = await _client.PutAsJsonAsync("/api/me/profile", new { displayName = " ", bio = new string('x', 301), language = "nl", timeZone = "Mars/Base", pronouns = new string('p', 21) });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var errors = (await Json(response)).GetProperty("errors");
        errors.GetProperty("displayName")[0].GetString().ShouldBe("Display name cannot be empty");
        errors.GetProperty("bio")[0].GetString().ShouldBe("Keep the bio to 300 characters");
        errors.GetProperty("language")[0].GetString().ShouldBe("Only English is available for now");
        errors.GetProperty("timeZone")[0].GetString().ShouldBe("Choose a time zone from the list");
        errors.GetProperty("pronouns")[0].GetString().ShouldBe("Keep pronouns to 20 characters");
    }

    [Fact]
    public async Task Writes_without_the_antiforgery_header_are_rejected()
    {
        _client.DefaultRequestHeaders.Remove("X-XSRF-TOKEN");

        var response = await _client.PutAsJsonAsync("/api/me/profile", new { displayName = "x", bio = "", language = "en", timeZone = "Europe/Amsterdam" });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Json(response)).GetProperty("type").GetString().ShouldBe("/errors/antiforgery");
    }

    [Fact]
    public async Task Preferences_are_stored_per_user()
    {
        (await Json(await _client.GetAsync(new Uri("/api/me/preferences", UriKind.Relative)))).GetProperty("accent").GetString().ShouldBe("purple");

        (await _client.PutAsJsonAsync("/api/me/preferences", new { theme = "oled", accent = "cyan", density = "compact", sidebarCollapsed = true })).StatusCode.ShouldBe(HttpStatusCode.OK);

        var saved = await Json(await _client.GetAsync(new Uri("/api/me/preferences", UriKind.Relative)));
        saved.GetProperty("theme").GetString().ShouldBe("oled");
        saved.GetProperty("accent").GetString().ShouldBe("cyan");
        saved.GetProperty("density").GetString().ShouldBe("compact");
        saved.GetProperty("sidebarCollapsed").GetBoolean().ShouldBeTrue();

        (await _client.PutAsJsonAsync("/api/me/preferences", new { theme = "light", accent = "cyan", density = "compact", sidebarCollapsed = true })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Notification_matrix_round_trips_and_email_stays_off()
    {
        var matrix = await Json(await _client.GetAsync(new Uri("/api/me/notification-preferences", UriKind.Relative)));
        matrix.GetProperty("events").GetArrayLength().ShouldBe(8);
        matrix.GetProperty("quietHoursEnabled").GetBoolean().ShouldBeTrue();
        matrix.GetProperty("quietHoursStart").GetString().ShouldBe("01:00");

        var events = matrix.GetProperty("events").EnumerateArray()
            .Select(e => new { @event = e.GetProperty("event").GetString(), inApp = !e.GetProperty("inApp").GetBoolean(), email = false, discordDm = e.GetProperty("discordDm").GetBoolean() })
            .ToArray();
        (await _client.PutAsJsonAsync("/api/me/notification-preferences", new { events, quietHoursEnabled = false })).StatusCode.ShouldBe(HttpStatusCode.OK);

        var saved = await Json(await _client.GetAsync(new Uri("/api/me/notification-preferences", UriKind.Relative)));
        saved.GetProperty("quietHoursEnabled").GetBoolean().ShouldBeFalse();
        saved.GetProperty("events")[0].GetProperty("inApp").GetBoolean().ShouldBe(events[0].inApp);

        var emailOn = events.Select(e => new { e.@event, e.inApp, email = true, e.discordDm }).ToArray();
        var refused = await _client.PutAsJsonAsync("/api/me/notification-preferences", new { events = emailOn, quietHoursEnabled = false });
        refused.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Json(refused)).GetProperty("errors").GetProperty("email")[0].GetString().ShouldBe("Email notifications are not available yet");
    }

    [Fact]
    public async Task Team_lists_the_shared_account()
    {
        var team = await Json(await _client.GetAsync(new Uri("/api/team", UriKind.Relative)));

        team.GetArrayLength().ShouldBe(1);
        team[0].GetProperty("displayName").GetString().ShouldBe("TroubleCouple");
        team[0].GetProperty("teamRole").GetString().ShouldBe("owner");
        team[0].GetProperty("access").GetString().ShouldBe("Full access");
    }

    [Fact]
    public async Task Integrations_show_twitch_connected_and_the_others_as_designed()
    {
        var list = await Json(await _client.GetAsync(new Uri("/api/integrations", UriKind.Relative)));
        var states = list.EnumerateArray().ToDictionary(i => i.GetProperty("provider").GetString()!, i => i.GetProperty("state").GetString());

        states.ShouldBe(new Dictionary<string, string?>
        {
            ["twitch"] = "connected",
            ["discord"] = "disconnected",
            ["youtube"] = "unavailable",
            ["streamelements"] = "disconnected",
            ["kick"] = "unavailable",
        });
        list[0].GetProperty("accountName").GetString().ShouldBe("troublecouple");
        list[0].GetProperty("permissionCount").GetInt32().ShouldBe(12); // D29 clips:edit, D30 channel:manage:clips
    }
}
