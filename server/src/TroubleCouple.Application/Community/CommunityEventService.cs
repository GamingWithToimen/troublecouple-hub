using System.Globalization;
using Microsoft.EntityFrameworkCore;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Application.Common;
using TroubleCouple.Application.Discord;
using TroubleCouple.Domain.Common;
using TroubleCouple.Domain.Community;
using TroubleCouple.Domain.Integrations;
using TroubleCouple.Domain.Outbox;
using TroubleCouple.Domain.Streams;

namespace TroubleCouple.Application.Community;

public sealed record CommunityEventDto(Guid Id, string Name, string Type, DateTimeOffset StartsAt, string? DiscordEventId);

/// <summary>Date (yyyy-MM-dd) and time (HH:mm) in workspace time, as the "Create event" form sends them.</summary>
public sealed record CreateEventRequest(string? Name, string? Type, string? Date, string? Time);

/// <summary>Community events ("Upcoming community events"); a Discord event becomes a Discord scheduled event through the outbox.</summary>
public sealed class CommunityEventService(IAppDbContext db, ILiveNotifier notifier, TimeProvider clock)
{
    public async Task<IReadOnlyList<CommunityEventDto>> UpcomingAsync(DateTimeOffset? from, CancellationToken cancellationToken)
    {
        var since = from ?? clock.GetUtcNow();
        return await db.CommunityEvents.AsNoTracking().Where(e => e.StartsAt >= since).OrderBy(e => e.StartsAt).Take(50)
            .Select(e => new CommunityEventDto(e.Id, e.Name, e.Type, e.StartsAt, e.DiscordScheduledEventId)).ToListAsync(cancellationToken);
    }

    public async Task<CommunityEventDto> CreateAsync(CreateEventRequest request, Guid userId, CancellationToken cancellationToken)
    {
        if (!DateOnly.TryParseExact(request.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            throw new DomainValidationException("date", "Pick a date");
        }

        if (!TimeOnly.TryParseExact(request.Time, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
        {
            throw new DomainValidationException("time", "Pick a time");
        }

        var zone = await db.Workspaces.AsNoTracking().Select(w => w.TimeZone).FirstAsync(cancellationToken);
        var now = clock.GetUtcNow();
        var e = CommunityEvent.Create(request.Name, request.Type, WorkspaceTime.ToUtc(date, time, zone), userId, now);
        db.CommunityEvents.Add(e);
        if (e.Type == CommunityEventTypes.DiscordEvent
            && await db.Integrations.AnyAsync(i => i.Provider == Providers.Discord && i.State == IntegrationStates.Connected, cancellationToken))
        {
            db.OutboxMessages.Add(OutboxMessage.Create(DiscordScheduledEventHandler.Type, "community_event", e.Id, "{}", now));
        }

        await db.SaveChangesAsync(cancellationToken);
        await notifier.CommunityChangedAsync(cancellationToken);
        return new CommunityEventDto(e.Id, e.Name, e.Type, e.StartsAt, null);
    }
}

/// <summary><c>discord.event.create</c>: an external scheduled event, two hours long, at "TroubleCouple Hub".</summary>
public sealed class DiscordScheduledEventHandler(IAppDbContext db, IDiscordApi discord) : IOutboxHandler
{
    public const string Type = "discord.event.create";
    public const string Location = "TroubleCouple Hub";
    public static readonly TimeSpan Length = TimeSpan.FromHours(2);

    string IOutboxHandler.Type => Type;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var e = await db.CommunityEvents.FirstOrDefaultAsync(x => x.Id == message.AggregateId, cancellationToken);
        if (e is null || e.DiscordScheduledEventId is not null)
        {
            return; // deleted meanwhile, or already created
        }

        string guildId;
        try
        {
            guildId = await DiscordConnectService.ConnectedGuildAsync(db, cancellationToken);
        }
        catch (ConflictException)
        {
            return;
        }

        var id = await DiscordConnection.GuardAsync(db, discord, () => discord.CreateScheduledEventAsync(guildId, e.Name, e.StartsAt, e.StartsAt + Length, Location, cancellationToken), cancellationToken);
        e.SetDiscordEventId(id);
        await db.SaveChangesAsync(cancellationToken);
    }
}
