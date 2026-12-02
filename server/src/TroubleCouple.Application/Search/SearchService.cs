using System.Globalization;
using Microsoft.EntityFrameworkCore;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Application.Authorization;
using TroubleCouple.Application.Common;
using TroubleCouple.Application.Community;
using TroubleCouple.Domain.Clips;
using TroubleCouple.Domain.Streams;

namespace TroubleCouple.Application.Search;

public sealed record SearchResultDto(string Kind, string Icon, string Label, string Sub, string Link);

/// <summary>Global search (api.md §4): streams, clips, members and sessions. The web app adds its own pages in front.</summary>
public sealed class SearchService(IAppDbContext db)
{
    public const int Max = 8;
    private const int MaxLength = 100;

    /// <param name="may">Whether the user has a permission; a source they may not read is skipped.</param>
    public async Task<IReadOnlyList<SearchResultDto>> SearchAsync(string? q, Func<string, bool> may, CancellationToken ct)
    {
        var term = q?.Trim() ?? string.Empty;
        new FieldErrors().Check(term.Length <= MaxLength, "q", "Search for at most 100 characters").ThrowIfAny();
        if (term.Length == 0)
        {
            return [];
        }

        var pattern = MemberService.LikePattern(term);
        var zone = await db.Workspaces.AsNoTracking().Select(w => w.TimeZone).FirstAsync(ct);
        var results = new List<SearchResultDto>();
        if (may(Permissions.StreamsRead))
        {
            var streams = await (
                from s in db.Streams.AsNoTracking()
                join c in db.Categories on s.CategoryId equals c.Id into cats
                from c in cats.DefaultIfEmpty()
                where s.DeletedAt == null
                    && (EF.Functions.Like(s.Title.ToLower(), pattern, "\\") || (c != null && EF.Functions.Like(c.Name.ToLower(), pattern, "\\")))
                orderby s.StartsAt descending
                select new { s.Id, s.Title, s.StartsAt }).Take(Max).ToListAsync(ct);
            results.AddRange(streams.Select(s => new SearchResultDto("stream", "radio", s.Title, Dated("Stream", s.StartsAt, zone), $"/streams?stream={s.Id}")));
        }

        if (may(Permissions.ClipsRead) && results.Count < Max)
        {
            var clips = await db.Clips.AsNoTracking()
                .Where(c => c.HubStatus != ClipStatuses.Archived
                    && (EF.Functions.Like(c.Title.ToLower(), pattern, "\\") || (c.GameName != null && EF.Functions.Like(c.GameName.ToLower(), pattern, "\\"))))
                .OrderByDescending(c => c.CreatedAtTwitch).Take(Max).Select(c => new { c.Id, c.Title, c.CreatedAtTwitch }).ToListAsync(ct);
            results.AddRange(clips.Select(c => new SearchResultDto("clip", "film", c.Title, Dated("Clip", c.CreatedAtTwitch, zone), $"/clips?clip={c.Id}")));
        }

        if (may(Permissions.CommunityRead) && results.Count < Max)
        {
            var members = await MemberService.Search(db.CommunityMembers.AsNoTracking(), term).OrderByDescending(m => m.LastSeenAt).Take(Max).ToListAsync(ct);
            results.AddRange(members.Select(m => new SearchResultDto("member", "user", m.Name, "Member", $"/community?member={m.Id}")));
        }

        // Sessions are open to every signed-in user, like GET /api/sessions.
        if (results.Count < Max)
        {
            var sessions = await (
                from s in db.GamingSessions.AsNoTracking()
                join c in db.Categories on s.CategoryId equals c.Id
                where EF.Functions.Like(s.Title.ToLower(), pattern, "\\") || EF.Functions.Like(c.Name.ToLower(), pattern, "\\")
                orderby s.StartsAt descending
                select new { s.Id, s.Title, s.StartsAt }).Take(Max).ToListAsync(ct);
            results.AddRange(sessions.Select(s => new SearchResultDto("session", "pad", s.Title, Dated("Session", s.StartsAt, zone), $"/sessions?session={s.Id}")));
        }

        return [.. results.Take(Max)];
    }

    /// <summary>"Stream · 24 Nov 2026": imported streams often share a title, the day tells them apart.</summary>
    private static string Dated(string kind, DateTimeOffset at, string zone) =>
        string.Create(CultureInfo.InvariantCulture, $"{kind} · {WorkspaceTime.ToLocal(at, zone).Date:d MMM yyyy}");
}
