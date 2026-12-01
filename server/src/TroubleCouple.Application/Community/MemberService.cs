using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Application.Auth;
using TroubleCouple.Application.Common;
using TroubleCouple.Application.Live;
using TroubleCouple.Domain.Community;
using TroubleCouple.Domain.Streams;

namespace TroubleCouple.Application.Community;

public sealed record MemberRowDto(Guid Id, string Name, string Role, DateTimeOffset? Since, int WatchHours, int ChatMessages, DateTimeOffset LastSeenAt, bool Online, bool Discord);

public sealed record MemberCountsDto(int All, int Mod, int Vip, int Sub, int Follower, int Banned);

public sealed record MemberPageDto(IReadOnlyList<MemberRowDto> Items, int Page, int TotalPages, int Total, MemberCountsDto Counts);

public sealed record MemberActivityDto(string Type, string Text, DateTimeOffset At);

public sealed record MemberNoteDto(Guid Id, string Author, string Body, DateTimeOffset At);

public sealed record MemberDetailDto(
    Guid Id, string Name, string Role, DateTimeOffset? Since, int WatchHours, int ChatMessages, DateTimeOffset LastSeenAt, bool Online, bool Discord,
    int SubMonths, string? TwitchLogin, string? DiscordUsername, bool Linked, IReadOnlyList<MemberActivityDto> Activity, IReadOnlyList<MemberNoteDto> Notes);

public sealed record NoteRequest(string? Body);

/// <summary>The members table, the member drawer, private notes and the CSV export (api.md §8).</summary>
public sealed class MemberService(IAppDbContext db, IHubUsers users, LiveTracker live, TimeProvider clock)
{
    public const int PageSize = 25;
    private static readonly TimeSpan OnlineWindow = TimeSpan.FromMinutes(10);

    public async Task<MemberPageDto> ListAsync(string? q, string? role, int page, CancellationToken cancellationToken)
    {
        var searched = Search(db.CommunityMembers.AsNoTracking(), q);
        var counts = await searched.GroupBy(_ => 1).Select(g => new MemberCountsDto(
            g.Count(),
            g.Count(m => !m.IsBanned && m.IsModerator),
            g.Count(m => !m.IsBanned && !m.IsModerator && m.IsVip),
            g.Count(m => !m.IsBanned && !m.IsModerator && !m.IsVip && m.IsSubscriber),
            g.Count(m => !m.IsBanned && !m.IsModerator && !m.IsVip && !m.IsSubscriber && m.TwitchUserId != null && m.FollowedAt != null),
            g.Count(m => m.IsBanned))).FirstOrDefaultAsync(cancellationToken) ?? new MemberCountsDto(0, 0, 0, 0, 0, 0);
        var filtered = Role(searched, role);
        var total = await filtered.CountAsync(cancellationToken);
        var totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize));
        page = Math.Clamp(page, 1, totalPages);
        var rows = await Ordered(filtered).Skip((page - 1) * PageSize).Take(PageSize).ToListAsync(cancellationToken);
        var now = clock.GetUtcNow();
        return new MemberPageDto([.. rows.Select(m => Row(m, now))], page, totalPages, total, counts);
    }

    public async Task<MemberDetailDto> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var m = await db.CommunityMembers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, cancellationToken) ?? throw new NotFoundException("This member no longer exists");
        var activity = (await db.ActivityEvents.AsNoTracking().Where(a => a.MemberId == id).OrderByDescending(a => a.OccurredAt).Take(10).ToListAsync(cancellationToken))
            .Select(a => new MemberActivityDto(a.Type, CommunityText.Drawer(a.Type, a.Data), a.OccurredAt)).ToList();
        if (m.TwitchLogin is { } login)
        {
            var clips = await db.Clips.AsNoTracking().Where(c => c.CreatorName.ToLower() == login).OrderByDescending(c => c.CreatedAtTwitch).Take(10)
                .Select(c => new { c.Title, c.CreatedAtTwitch }).ToListAsync(cancellationToken);
            activity.AddRange(clips.Select(c => new MemberActivityDto("clip", $"Created a clip: {c.Title}", c.CreatedAtTwitch)));
        }

        var notes = await NotesAsync(id, cancellationToken);
        var r = Row(m, clock.GetUtcNow());
        return new MemberDetailDto(
            r.Id, r.Name, r.Role, r.Since, r.WatchHours, r.ChatMessages, r.LastSeenAt, r.Online, r.Discord, m.SubMonths, m.TwitchLogin, m.DiscordUsername, m.IsLinked,
            [.. activity.OrderByDescending(a => a.At).Take(10)], notes);
    }

    public async Task<MemberNoteDto> AddNoteAsync(Guid id, Guid userId, NoteRequest request, CancellationToken cancellationToken)
    {
        if (!await db.CommunityMembers.AnyAsync(m => m.Id == id, cancellationToken))
        {
            throw new NotFoundException("This member no longer exists");
        }

        var note = MemberNote.Create(id, userId, request.Body, clock.GetUtcNow());
        db.MemberNotes.Add(note);
        await db.SaveChangesAsync(cancellationToken);
        var author = await users.FindByIdAsync(userId, cancellationToken);
        return new MemberNoteDto(note.Id, author?.DisplayName ?? "Team", note.Body, note.CreatedAt);
    }

    /// <summary>All members matching the filters as CSV (RFC 4180), times in workspace time.</summary>
    public async Task<string> ExportAsync(string? q, string? role, CancellationToken cancellationToken)
    {
        var zone = await db.Workspaces.AsNoTracking().Select(w => w.TimeZone).FirstAsync(cancellationToken);
        var rows = await Ordered(Role(Search(db.CommunityMembers.AsNoTracking(), q), role)).ToListAsync(cancellationToken);
        var csv = new StringBuilder("Name,Role,Since,Watch hours,Chat messages,Last seen,Twitch,Discord\r\n");
        foreach (var m in rows)
        {
            var since = m.FollowedAt ?? m.JoinedDiscordAt;
            var (seenDate, seenTime) = WorkspaceTime.ToLocal(m.LastSeenAt, zone);
            string[] cells =
            [
                m.Name, RoleLabel(m.DisplayRole),
                since is { } s ? WorkspaceTime.ToLocal(s, zone).Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : string.Empty,
                Hours(m.WatchMinutesEstimate).ToString(CultureInfo.InvariantCulture), m.ChatMessageCount.ToString(CultureInfo.InvariantCulture),
                $"{seenDate:yyyy-MM-dd} {seenTime:HH\\:mm}", m.TwitchLogin ?? string.Empty, m.DiscordUsername ?? string.Empty,
            ];
            csv.Append(string.Join(',', cells.Select(Quote))).Append("\r\n");
        }

        return csv.ToString();
    }

    private async Task<IReadOnlyList<MemberNoteDto>> NotesAsync(Guid id, CancellationToken cancellationToken)
    {
        var notes = await db.MemberNotes.AsNoTracking().Where(n => n.MemberId == id).OrderByDescending(n => n.CreatedAt).ToListAsync(cancellationToken);
        var names = (await users.ListAsync(cancellationToken)).ToDictionary(u => u.Id, u => u.DisplayName);
        return [.. notes.Select(n => new MemberNoteDto(n.Id, n.AuthorUserId is { } a && names.TryGetValue(a, out var name) ? name : "Team", n.Body, n.CreatedAt))];
    }

    private MemberRowDto Row(CommunityMember m, DateTimeOffset now) => new(
        m.Id, m.Name, m.DisplayRole, m.FollowedAt ?? m.JoinedDiscordAt, Hours(m.WatchMinutesEstimate), m.ChatMessageCount, m.LastSeenAt,
        live.Current is not null && now - m.LastSeenAt <= OnlineWindow, m.DiscordUserId is not null);

    private static int Hours(int minutes) => (int)Math.Round(minutes / 60.0, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Case-insensitive search as <c>lower(column) LIKE '%term%'</c>, which the trigram indexes on lower(...) serve.
    /// Members who left the Discord server (Discord-only) are not listed.
    /// </summary>
    public static IQueryable<CommunityMember> Search(IQueryable<CommunityMember> query, string? q)
    {
        query = query.Where(m => m.LeftDiscordAt == null);
        if (string.IsNullOrWhiteSpace(q))
        {
            return query;
        }

        var pattern = LikePattern(q);
        return query.Where(m => (m.TwitchLogin != null && EF.Functions.Like(m.TwitchLogin.ToLower(), pattern, "\\"))
            || (m.TwitchDisplayName != null && EF.Functions.Like(m.TwitchDisplayName.ToLower(), pattern, "\\"))
            || (m.DiscordUsername != null && EF.Functions.Like(m.DiscordUsername.ToLower(), pattern, "\\")));
    }

    /// <summary>"%term%" with % _ and \ taken literally.</summary>
    public static string LikePattern(string q)
    {
        var term = q.Trim().ToLowerInvariant().Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);
        return $"%{term}%";
    }

    /// <summary>Filters by the derived display role, so each member is in exactly one segment; an unknown role means all.</summary>
    private static IQueryable<CommunityMember> Role(IQueryable<CommunityMember> query, string? role) => role switch
    {
        MemberRoles.Banned => query.Where(m => m.IsBanned),
        MemberRoles.Mod => query.Where(m => !m.IsBanned && m.IsModerator),
        MemberRoles.Vip => query.Where(m => !m.IsBanned && !m.IsModerator && m.IsVip),
        MemberRoles.Sub => query.Where(m => !m.IsBanned && !m.IsModerator && !m.IsVip && m.IsSubscriber),
        MemberRoles.Follower => query.Where(m => !m.IsBanned && !m.IsModerator && !m.IsVip && !m.IsSubscriber && m.TwitchUserId != null && m.FollowedAt != null),
        _ => query,
    };

    private static IQueryable<CommunityMember> Ordered(IQueryable<CommunityMember> query) =>
        query.OrderByDescending(m => m.LastSeenAt).ThenBy(m => m.TwitchDisplayName ?? m.TwitchLogin ?? m.DiscordUsername);

    private static string RoleLabel(string role) => role switch
    {
        MemberRoles.Mod => "Moderator",
        MemberRoles.Vip => "VIP",
        MemberRoles.Sub => "Subscriber",
        MemberRoles.Follower => "Follower",
        MemberRoles.Banned => "Banned",
        MemberRoles.Viewer => "Viewer",
        _ => "Discord",
    };

    /// <summary>
    /// RFC 4180 quoting, after neutralising formula injection: a cell that starts with = + - @ tab or CR gets a leading
    /// apostrophe, so a spreadsheet shows it as text (a Discord nickname is free text).
    /// </summary>
    private static string Quote(string cell)
    {
        if (cell.Length > 0 && "=+-@\t\r".Contains(cell[0]))
        {
            cell = "'" + cell;
        }

        return cell.IndexOfAny([',', '"', '\r', '\n']) >= 0 ? $"\"{cell.Replace("\"", "\"\"")}\"" : cell;
    }
}
