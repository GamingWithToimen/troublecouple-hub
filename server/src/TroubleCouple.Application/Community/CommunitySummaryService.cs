using Microsoft.EntityFrameworkCore;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Domain.Community;
using TroubleCouple.Domain.Integrations;
using TroubleCouple.Domain.Streams;

namespace TroubleCouple.Application.Community;

public sealed record CountThisMonthDto(int Total, int ThisMonth);

public sealed record ChattersDto(int Total, int NewThisMonth);

public sealed record DiscordKpiDto(bool Connected, int Members, int ThisWeek);

public sealed record CommunitySummaryDto(CountThisMonthDto Followers, ChattersDto ActiveChatters, CountThisMonthDto Subscribers, DiscordKpiDto Discord);

public sealed record ModerationSummaryDto(int Timeouts, int Bans, int AutomodHolds);

public sealed record ActivityDto(Guid Id, string Type, string Actor, string Text, DateTimeOffset At);

/// <summary>The Community page tiles and the activity feed. Months and weeks are counted in workspace time.</summary>
public sealed class CommunitySummaryService(IAppDbContext db, TimeProvider clock)
{
    public async Task<CommunitySummaryDto> SummaryAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var zone = await db.Workspaces.AsNoTracking().Select(w => w.TimeZone).FirstAsync(cancellationToken);
        var today = WorkspaceTime.ToLocal(now, zone).Date;
        var monthStart = WorkspaceTime.ToUtc(new DateOnly(today.Year, today.Month, 1), TimeOnly.MinValue, zone);
        var members = db.CommunityMembers.AsNoTracking();
        var activity = db.ActivityEvents.AsNoTracking().Where(a => a.OccurredAt >= monthStart);
        var since30 = now.AddDays(-30);

        var followers = new CountThisMonthDto(
            await members.CountAsync(m => m.FollowedAt != null, cancellationToken), await activity.CountAsync(a => a.Type == ActivityTypes.Follow, cancellationToken));
        var chatters = new ChattersDto(
            await members.CountAsync(m => m.LastChatAt >= since30, cancellationToken), await members.CountAsync(m => m.FirstChatAt >= monthStart, cancellationToken));
        var subscribers = new CountThisMonthDto(
            await members.CountAsync(m => m.IsSubscriber, cancellationToken), await activity.CountAsync(a => a.Type == ActivityTypes.Subscribe, cancellationToken));

        var connected = await db.Integrations.AnyAsync(i => i.Provider == Providers.Discord && i.State == IntegrationStates.Connected, cancellationToken);
        var discord = new DiscordKpiDto(false, 0, 0);
        if (connected)
        {
            var count = await db.DiscordGuilds.AsNoTracking().Select(g => (int?)g.MemberCount).FirstOrDefaultAsync(cancellationToken) ?? 0;
            var weekFrom = today.AddDays(-6);
            var joins = await db.DiscordDailyStats.AsNoTracking().Where(d => d.Date >= weekFrom && d.Date <= today).SumAsync(d => d.Joins, cancellationToken);
            discord = new DiscordKpiDto(true, count, joins);
        }

        return new CommunitySummaryDto(followers, chatters, subscribers, discord);
    }

    /// <summary>Timeouts (including AutoMod denials), bans and AutoMod holds on Twitch plus Discord AutoMod blocks.</summary>
    public async Task<ModerationSummaryDto> ModerationAsync(int days, CancellationToken cancellationToken)
    {
        days = Math.Clamp(days, 1, 90);
        var now = clock.GetUtcNow();
        var since = now.AddDays(-days);
        var zone = await db.Workspaces.AsNoTracking().Select(w => w.TimeZone).FirstAsync(cancellationToken);
        var today = WorkspaceTime.ToLocal(now, zone).Date;
        var actions = db.ModerationActions.AsNoTracking().Where(a => a.PerformedAt >= since && a.Result == ModerationResults.Succeeded);
        var timeouts = await actions.CountAsync(a => a.Action == ModerationActions.Timeout || a.Action == ModerationActions.MessageDeny, cancellationToken);
        var bans = await actions.CountAsync(a => a.Action == ModerationActions.Ban, cancellationToken);
        var holds = await db.ModerationQueueItems.AsNoTracking().CountAsync(i => i.HeldAt >= since, cancellationToken);
        var fromDay = today.AddDays(1 - days);
        var blocks = await db.DiscordDailyStats.AsNoTracking().Where(d => d.Date >= fromDay && d.Date <= today).SumAsync(d => d.AutomodBlocks, cancellationToken);
        return new ModerationSummaryDto(timeouts, bans, holds + blocks);
    }

    public async Task<IReadOnlyList<ActivityDto>> ActivityAsync(int limit, CancellationToken cancellationToken)
    {
        var items = await db.ActivityEvents.AsNoTracking().OrderByDescending(a => a.OccurredAt).Take(Math.Clamp(limit, 1, 50)).ToListAsync(cancellationToken);
        return [.. items.Select(a => new ActivityDto(a.Id, a.Type, a.ActorName, CommunityText.Feed(a.Type, a.ActorName, a.Data), a.OccurredAt))];
    }
}
