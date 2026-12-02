using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using TroubleCouple.Api.IntegrationTests.Community;
using TroubleCouple.Application.Notifications;
using TroubleCouple.Domain.Streams;
using TroubleCouple.Infrastructure.Persistence;

namespace TroubleCouple.Api.IntegrationTests.Notifications;

/// <summary>D34: Monday 09:00 workspace time over the week before. 30 Nov 2026 is a Monday; Amsterdam is UTC+1.</summary>
[Collection(DatabaseCollection.Name)]
public sealed class WeeklyReportTests(PostgresFixture db) : IAsyncLifetime
{
    private static readonly DateTimeOffset MondayNine = Utc("2026-11-30T08:00:00Z");
    private HubFactory _factory = null!;
    private int _streams;

    private static DateTimeOffset Utc(string s) => DateTimeOffset.Parse(s, System.Globalization.CultureInfo.InvariantCulture);

    public async Task InitializeAsync()
    {
        _factory = new HubFactory(db.ConnectionString);
        await CommunitySeed.ResetAsync(_factory);
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    private async Task<T> Db<T>(Func<AppDbContext, Task<T>> work)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private Task Stream(string start, decimal avg, int followers, double hours = 2) => Db(async c =>
    {
        var at = Utc(start);
        var s = Broadcast.FromTwitchBroadcast($"b{++_streams}", "Stream", at, TimeSpan.FromHours(hours), await c.Users.Select(u => u.Id).SingleAsync());
        c.Streams.Add(s);
        c.StreamStats.Add(StreamStats.FromImport(s.Id, avg, 20, followers, 0, (int)(hours * 60), at));
        return await c.SaveChangesAsync();
    });

    private async Task RunAt(DateTimeOffset at)
    {
        _factory.Clock.SetUtcNow(at);
        await using var scope = _factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<NotificationJobService>().RunAsync(CancellationToken.None);
    }

    private async Task<string[]> Reports()
    {
        var rows = await Db(c => c.Notifications.AsNoTracking().Where(n => n.Type == "weekly_report").ToListAsync());
        return [.. rows.Select(n => string.Concat(JsonSerializer.Deserialize<NotificationSpan[]>(n.TitleJson, JsonSerializerOptions.Web)!.Select(s => s.Bold ? $"**{s.Text}**" : s.Text)) + "|" + n.Link)];
    }

    [Fact]
    public async Task Sends_on_monday_0900()
    {
        await Stream("2026-11-24T19:00:00Z", 12.5m, 3);
        await Stream("2026-11-27T19:00:00Z", 7.5m, 1, 1.5);
        await Stream("2026-11-23T19:00:00Z", 10m, 0, 1);
        await Stream("2026-11-30T07:00:00Z", 99m, 99);

        await RunAt(MondayNine.AddMinutes(-1));
        (await Reports()).ShouldBeEmpty();
        await RunAt(MondayNine);
        (await Reports()).ShouldBe(["Last week: **10 average viewers**, 4.5 h streamed, 4 new followers|/analytics"]);
    }

    [Theory]
    [InlineData("8", "Average viewers up 25% on the week before.")]
    [InlineData("20", "Average viewers down 50% on the week before.")]
    [InlineData("10", "Average viewers the same as the week before.")]
    public async Task Compares_with_the_week_before(string before, string expected)
    {
        await Stream("2026-11-18T19:00:00Z", decimal.Parse(before, System.Globalization.CultureInfo.InvariantCulture), 0);
        await Stream("2026-11-24T19:00:00Z", 10m, 1);
        await RunAt(MondayNine);
        (await Reports()).Single().ShouldBe($"Last week: **10 average viewers**, 2 h streamed, 1 new follower. {expected}|/analytics");
    }

    [Fact]
    public async Task Restart_at_0905_sends_once()
    {
        await Stream("2026-11-24T19:00:00Z", 10m, 1);
        await RunAt(MondayNine);
        await RunAt(MondayNine.AddMinutes(5));
        (await Reports()).Length.ShouldBe(1);
    }

    [Fact]
    public async Task Late_start_on_monday_still_sends()
    {
        await Stream("2026-11-24T19:00:00Z", 10m, 1);
        await RunAt(MondayNine.AddHours(14));
        (await Reports()).Length.ShouldBe(1);
    }

    [Fact]
    public async Task Tuesday_sends_nothing()
    {
        await Stream("2026-11-24T19:00:00Z", 10m, 1);
        await RunAt(MondayNine.AddHours(15)); // Tuesday 00:00
        (await Reports()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Week_without_streams_sends_nothing()
    {
        await RunAt(MondayNine);
        (await Reports()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Clock_change_week_uses_workspace_time()
    {
        // Summer time starts on Sunday 28 March 2027: that Sunday ends at 22:00 UTC.
        await Stream("2027-03-28T21:30:00Z", 10m, 1);
        await Stream("2027-03-28T22:30:00Z", 50m, 5);
        await RunAt(Utc("2027-03-29T07:00:00Z"));
        (await Reports()).Single().ShouldStartWith("Last week: **10 average viewers**");
    }

    [Fact]
    public async Task Notifications_older_than_90_days_are_deleted()
    {
        async Task Old(int days) => await Db(async c =>
        {
            await NotificationService.RaiseAsync(c, MondayNine.AddDays(-days), new NotificationDraft("new_clip", "scissors", [new($"{days}", false)], "/clips", null), CancellationToken.None);
            return await c.SaveChangesAsync();
        });
        await Old(91);
        await Old(89);
        await RunAt(MondayNine);
        (await Db(c => c.Notifications.CountAsync())).ShouldBe(1);
    }
}
