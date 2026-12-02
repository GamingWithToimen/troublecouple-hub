using System.Globalization;
using Microsoft.EntityFrameworkCore;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Application.Auth;
using TroubleCouple.Application.Common;
using TroubleCouple.Domain.Community;
using TroubleCouple.Domain.Discord;
using TroubleCouple.Domain.Integrations;
using TroubleCouple.Domain.Sessions;
using TroubleCouple.Domain.Streams;

namespace TroubleCouple.Application.Sessions;

/// <summary>
/// Gaming sessions (api.md §10). Joins and leaves lock the session row so two at once cannot overfill it; every change
/// queues the Discord post edit and tells the browsers (<c>sessionsChanged</c>).
/// </summary>
public sealed class SessionService(IAppDbContext db, IHubUsers users, ILiveNotifier notifier, TimeProvider clock)
{
    public const string Changed = "This session changed in another tab. Reload to see the latest version";
    public const string Tabs = "upcoming|mine|past";

    public async Task<IReadOnlyList<SessionCardDto>> ListAsync(string? tab, Guid userId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var query = db.GamingSessions.AsNoTracking().Include(s => s.Participants).Where(s => s.Status != SessionStatuses.Cancelled);
        List<GamingSession> sessions;
        if (tab == "past")
        {
            sessions = await query.Where(s => s.StartsAt <= now).OrderByDescending(s => s.StartsAt).Take(50).ToListAsync(cancellationToken);
        }
        else
        {
            query = query.Where(s => s.StartsAt > now);
            if (tab == "mine")
            {
                query = query.Where(s => s.HostUserId == userId || s.Participants.Any(p => p.UserId == userId));
            }

            sessions = await query.OrderBy(s => s.StartsAt).ToListAsync(cancellationToken);
        }

        var context = await ContextAsync(sessions, cancellationToken);
        return [.. sessions.Select(s => Card<SessionCardDto>(s, userId, now, context))];
    }

    public async Task<SessionDetailDto> GetAsync(Guid id, Guid userId, CancellationToken cancellationToken)
    {
        var s = await db.GamingSessions.AsNoTracking().Include(x => x.Participants).FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
            ?? throw new NotFoundException("This session no longer exists");
        var now = clock.GetUtcNow();
        var context = await ContextAsync([s], cancellationToken);
        var joined = s.Participants.Where(p => p.Status == ParticipantStatuses.Joined).OrderBy(p => p.JoinedAt).ToList();
        var waiting = s.Participants.Where(p => p.Status == ParticipantStatuses.Waitlisted).OrderBy(p => p.WaitlistPosition).ToList();
        var settings = await db.DiscordNotificationSettings.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        var guild = await GuildIdAsync(cancellationToken);
        return Card<SessionDetailDto>(s, userId, now, context) with
        {
            Etag = s.Revision.ToString(CultureInfo.InvariantCulture),
            PlayersAll = [.. joined.Select(p => new SessionParticipantDto(p.Id, context.Name(p), context.Avatar(p), p.UserId == s.HostUserId, p.UserId == userId, p.Source))],
            Waitlist = [.. waiting.Select(p => new SessionWaitDto(p.Id, context.Name(p), p.WaitlistPosition ?? 0))],
            DiscordUrl = guild is not null && settings?.SessionChannelId is { } channel && s.DiscordMessageId is { } message
                ? $"https://discord.com/channels/{guild}/{channel}/{message}"
                : null,
        };
    }

    public async Task<SessionDetailDto> CreateAsync(SessionRequest request, Guid userId, CancellationToken cancellationToken)
    {
        var (categoryId, startsAt) = await ValidateAsync(request, cancellationToken);
        var now = clock.GetUtcNow();
        var s = GamingSession.Create(
            categoryId, request.Title, startsAt, request.Platform, request.MaxPlayers, userId, request.VoiceChannelId, request.Audience, request.Notes, now);
        if (request.AddMe)
        {
            s.Join(null, userId, ParticipantSources.Hub, now);
        }

        db.GamingSessions.Add(s);
        db.CommunityEvents.Add(CommunityEvent.ForSession(s, userId, now));
        await DiscordSessionPost.QueueAsync(db, s.Id, now, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await NotifyAsync(cancellationToken);
        return await GetAsync(s.Id, userId, cancellationToken);
    }

    /// <summary>Edit under the session lock (review I1): a join in progress is counted before max players is checked.</summary>
    public async Task<SessionDetailDto> UpdateAsync(Guid id, SessionRequest request, string? ifMatch, Guid userId, CancellationToken cancellationToken)
    {
        var (categoryId, startsAt) = await ValidateAsync(request, cancellationToken);
        await using (var transaction = await db.BeginTransactionAsync(cancellationToken))
        {
            await EditLockedAsync(id, request, ifMatch, categoryId, startsAt, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        await NotifyAsync(cancellationToken);
        return await GetAsync(id, userId, cancellationToken);
    }

    private async Task EditLockedAsync(Guid id, SessionRequest request, string? ifMatch, Guid categoryId, DateTimeOffset startsAt, CancellationToken cancellationToken)
    {
        var s = await LockedAsync(id, cancellationToken);
        if (ifMatch is null || ifMatch.Trim('"', ' ', 'W', '/') != s.Revision.ToString(CultureInfo.InvariantCulture))
        {
            throw new PreconditionFailedException(Changed);
        }

        var now = clock.GetUtcNow();
        foreach (var promoted in s.Edit(categoryId, request.Title, startsAt, request.Platform, request.MaxPlayers, request.VoiceChannelId, request.Audience, request.Notes, now))
        {
            await SessionNotifications.QueuePromotionAsync(db, s, promoted, now, cancellationToken);
        }

        if (await db.CommunityEvents.FirstOrDefaultAsync(e => e.GamingSessionId == id, cancellationToken) is { } ev)
        {
            ev.FollowSession(s);
        }

        await DiscordSessionPost.QueueAsync(db, s.Id, now, cancellationToken);
        await SaveAsync(cancellationToken);
    }

    public async Task<SessionDetailDto> CancelAsync(Guid id, Guid userId, CancellationToken cancellationToken)
    {
        await using (var transaction = await db.BeginTransactionAsync(cancellationToken))
        {
            var s = await LockedAsync(id, cancellationToken);
            s.Cancel(clock.GetUtcNow());
            await db.CommunityEvents.Where(e => e.GamingSessionId == id).ExecuteDeleteAsync(cancellationToken);
            await DiscordSessionPost.QueueAsync(db, s.Id, clock.GetUtcNow(), cancellationToken);
            await SaveAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        await NotifyAsync(cancellationToken);
        return await GetAsync(id, userId, cancellationToken);
    }

    public async Task<SessionDetailDto> SetResultAsync(Guid id, SessionResultRequest request, Guid userId, CancellationToken cancellationToken)
    {
        await using (var transaction = await db.BeginTransactionAsync(cancellationToken))
        {
            var s = await LockedAsync(id, cancellationToken);
            s.SetResult(request.Result, request.MvpParticipantId, clock.GetUtcNow());
            await SaveAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        await NotifyAsync(cancellationToken);
        return await GetAsync(id, userId, cancellationToken);
    }

    public async Task<SessionJoinDto> JoinAsync(Guid id, Guid userId, CancellationToken cancellationToken)
    {
        var r = await JoinCoreAsync(id, null, userId, ParticipantSources.Hub, cancellationToken);
        return new SessionJoinDto(r.Status, r.Position);
    }

    public async Task<SessionJoinDto> LeaveAsync(Guid id, Guid userId, CancellationToken cancellationToken)
    {
        await LeaveCoreAsync(id, null, userId, cancellationToken);
        return new SessionJoinDto("left", null);
    }

    /// <summary>Join under a row lock (database.md §3.6): two joins for the last slot fill it once.</summary>
    public async Task<JoinResult> JoinCoreAsync(Guid sessionId, Guid? memberId, Guid? userId, string source, CancellationToken cancellationToken)
    {
        JoinResult result;
        await using (var transaction = await db.BeginTransactionAsync(cancellationToken))
        {
            var s = await LockedAsync(sessionId, cancellationToken);
            var now = clock.GetUtcNow();
            result = s.Join(memberId, userId, source, now);
            if (result.Changed)
            {
                if (memberId is { } member && result.Status == ParticipantStatuses.Joined
                    && await db.CommunityMembers.FirstOrDefaultAsync(m => m.Id == member, cancellationToken) is { } player)
                {
                    await Notifications.NotificationService.RaiseAsync(
                        db, now, new("session_joined", "pad", [new(player.Name, true), new($" joined {s.Title}", false)], $"/sessions?session={s.Id}", $"join:{s.Id}:{member}"), cancellationToken);
                }

                await DiscordSessionPost.QueueAsync(db, s.Id, now, cancellationToken);
                await db.SaveChangesAsync(cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        }

        if (result.Changed)
        {
            await NotifyAsync(cancellationToken);
        }

        return result;
    }

    /// <summary>Leave under the same lock; waitlist number 1 moves up into the free slot.</summary>
    public async Task<LeaveResult> LeaveCoreAsync(Guid sessionId, Guid? memberId, Guid? userId, CancellationToken cancellationToken)
    {
        LeaveResult result;
        await using (var transaction = await db.BeginTransactionAsync(cancellationToken))
        {
            var s = await LockedAsync(sessionId, cancellationToken);
            var now = clock.GetUtcNow();
            result = s.Leave(memberId, userId, now);
            if (result.Changed)
            {
                await SessionNotifications.QueuePromotionAsync(db, s, result.Promoted, now, cancellationToken);
                await DiscordSessionPost.QueueAsync(db, s.Id, now, cancellationToken);
                await db.SaveChangesAsync(cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        }

        if (result.Changed)
        {
            await NotifyAsync(cancellationToken);
        }

        return result;
    }

    private async Task<GamingSession> LockedAsync(Guid id, CancellationToken cancellationToken)
    {
        await db.LockSessionAsync(id, cancellationToken);
        return await db.GamingSessions.Include(s => s.Participants).FirstOrDefaultAsync(s => s.Id == id, cancellationToken)
            ?? throw new NotFoundException("This session no longer exists");
    }

    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new PreconditionFailedException(Changed);
        }
    }

    private async Task NotifyAsync(CancellationToken cancellationToken)
    {
        await notifier.SessionsChangedAsync(cancellationToken);
        await notifier.CommunityChangedAsync(cancellationToken);
    }

    private async Task<(Guid CategoryId, DateTimeOffset StartsAt)> ValidateAsync(SessionRequest r, CancellationToken cancellationToken)
    {
        var errors = new FieldErrors();
        var dateOk = DateOnly.TryParseExact(r.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date);
        var timeOk = TimeOnly.TryParseExact(r.Time, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time);
        var categoryOk = r.CategoryId is { } c && await db.Categories.AnyAsync(x => x.Id == c, cancellationToken);
        var voiceOk = string.IsNullOrWhiteSpace(r.VoiceChannelId)
            || await db.DiscordChannels.AnyAsync(x => x.ChannelId == r.VoiceChannelId && (x.Type == DiscordChannelTypes.Voice || x.Type == DiscordChannelTypes.Stage), cancellationToken);
        errors.Check(dateOk, "date", "Pick a future date")
            .Check(timeOk, "time", "Pick a start time")
            .Check(categoryOk, "categoryId", "Choose a game")
            .Check(voiceOk, "voiceChannelId", "Pick a voice channel")
            .ThrowIfAny();

        var zone = await db.Workspaces.AsNoTracking().Select(w => w.TimeZone).FirstAsync(cancellationToken);
        return (r.CategoryId!.Value, WorkspaceTime.ToUtc(date, time, zone));
    }

    private Task<string?> GuildIdAsync(CancellationToken cancellationToken) =>
        db.Integrations.AsNoTracking().Where(i => i.Provider == Providers.Discord && i.State == IntegrationStates.Connected).Select(i => i.ExternalAccountId)
            .FirstOrDefaultAsync(cancellationToken);

    private sealed record Context(
        IReadOnlyDictionary<Guid, Category> Games, IReadOnlyDictionary<Guid, HubUser> Users, IReadOnlyDictionary<Guid, string> Members,
        IReadOnlyDictionary<string, string> Voices)
    {
        public string Name(SessionParticipant p) =>
            p.UserId is { } u ? Users.TryGetValue(u, out var user) ? user.DisplayName : "Team member" : Members.GetValueOrDefault(p.MemberId!.Value, "Someone");

        public string? Avatar(SessionParticipant p) => p.UserId is { } u && Users.TryGetValue(u, out var user) ? user.AvatarUrl : null;
    }

    private async Task<Context> ContextAsync(IReadOnlyCollection<GamingSession> sessions, CancellationToken cancellationToken)
    {
        var categoryIds = sessions.Select(s => s.CategoryId).Distinct().ToList();
        var memberIds = sessions.SelectMany(s => s.Participants).Where(p => p.MemberId is not null).Select(p => p.MemberId!.Value).Distinct().ToList();
        var games = await db.Categories.AsNoTracking().Where(c => categoryIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, cancellationToken);
        var members = await db.CommunityMembers.AsNoTracking().Where(m => memberIds.Contains(m.Id))
            .Select(m => new { m.Id, Name = m.TwitchDisplayName ?? m.TwitchLogin ?? m.DiscordUsername ?? "Someone" }).ToDictionaryAsync(m => m.Id, m => m.Name, cancellationToken);
        var voices = await db.DiscordChannels.AsNoTracking().Where(c => c.Type == DiscordChannelTypes.Voice || c.Type == DiscordChannelTypes.Stage)
            .ToDictionaryAsync(c => c.ChannelId, c => c.Name, cancellationToken);
        var hubUsers = (await users.ListAsync(cancellationToken)).ToDictionary(u => u.Id);
        return new Context(games, hubUsers, members, voices);
    }

    private static T Card<T>(GamingSession s, Guid userId, DateTimeOffset now, Context c)
        where T : SessionCardDto, new()
    {
        var mine = s.Participants.FirstOrDefault(p => p.UserId == userId);
        var game = c.Games.TryGetValue(s.CategoryId, out var g) ? new SessionGameDto(g.Id, g.Name, g.BoxArtUrl) : new SessionGameDto(s.CategoryId, "Game", string.Empty);
        var mvp = s.MvpParticipantId is { } mvpId && s.Participants.FirstOrDefault(p => p.Id == mvpId) is { } m ? new SessionNameDto(c.Name(m)) : null;
        return new T
        {
            Id = s.Id,
            Title = s.Title,
            Game = game,
            StartsAt = s.StartsAt,
            Platform = s.Platform,
            MaxPlayers = s.MaxPlayers,
            Joined = s.JoinedCount,
            Waiting = s.WaitingCount,
            Status = s.Status,
            ShownStatus = s.ShownStatus(now),
            Host = new SessionHostDto(s.HostUserId, c.Users.TryGetValue(s.HostUserId, out var host) ? host.DisplayName : "Team member"),
            Voice = s.VoiceChannelId is { } v ? new SessionVoiceDto(v, c.Voices.GetValueOrDefault(v, "voice")) : null,
            Audience = s.Audience,
            Notes = s.Notes,
            Players = [.. s.Participants.Where(p => p.Status == ParticipantStatuses.Joined).OrderBy(p => p.JoinedAt).Take(8).Select(p => new SessionPlayerDto(c.Name(p), c.Avatar(p)))],
            Me = mine?.Status,
            MyPosition = mine?.WaitlistPosition,
            Result = s.ResultText,
            Mvp = mvp,
        };
    }
}
