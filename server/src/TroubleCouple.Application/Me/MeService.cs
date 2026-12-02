using Microsoft.EntityFrameworkCore;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Application.Auth;
using TroubleCouple.Application.Common;
using TroubleCouple.Domain.Users;

namespace TroubleCouple.Application.Me;

public sealed record ProfileDto(string DisplayName, string? TwitchLogin, string? AvatarUrl, string Bio, string Language, string TimeZone, string? Pronouns);

public sealed record UpdateProfileRequest(string? DisplayName, string? Bio, string? Language, string? TimeZone, string? Pronouns);

public sealed record PreferencesDto(string Theme, string Accent, string Density, bool SidebarCollapsed);

public sealed record NotificationRowDto(string Event, bool InApp, bool Email, bool DiscordDm);

public sealed record NotificationPreferencesDto(IReadOnlyList<NotificationRowDto> Events, bool QuietHoursEnabled, string QuietHoursStart, string QuietHoursEnd, IReadOnlyList<DmRecipientDto> DmRecipients);

public sealed record DmRecipientDto(string DiscordUserId, string Name);

public sealed record UpdateNotificationPreferencesRequest(IReadOnlyList<NotificationRowDto>? Events, bool QuietHoursEnabled, IReadOnlyList<string>? DmRecipientIds = null);

/// <summary>Profile, appearance and notification matrix of the signed-in user (api.md §3).</summary>
public sealed class MeService(IHubUsers users, IAppDbContext db)
{
    public Task<ProfileDto?> GetProfileAsync(Guid userId, CancellationToken cancellationToken) => users.GetProfileAsync(userId, cancellationToken);

    public async Task<ProfileDto> UpdateProfileAsync(Guid userId, UpdateProfileRequest request, CancellationToken cancellationToken)
    {
        var displayName = request.DisplayName?.Trim() ?? string.Empty;
        var bio = request.Bio?.Trim() ?? string.Empty;
        var pronouns = string.IsNullOrWhiteSpace(request.Pronouns) ? null : request.Pronouns.Trim();
        new FieldErrors()
            .Check(displayName.Length > 0, "displayName", "Display name cannot be empty")
            .Check(displayName.Length <= 25, "displayName", "Use at most 25 characters")
            .Check(bio.Length <= 300, "bio", "Keep the bio to 300 characters")
            // English only for now; the UI is i18n-ready and Dutch follows later (D19).
            .Check(request.Language == "en", "language", "Only English is available for now")
            .Check(request.TimeZone is not null && TimeZoneInfo.TryFindSystemTimeZoneById(request.TimeZone, out _), "timeZone", "Choose a time zone from the list")
            .Check(pronouns is null || pronouns.Length <= 20, "pronouns", "Keep pronouns to 20 characters")
            .ThrowIfAny();

        await users.UpdateProfileAsync(userId, new UpdateProfileRequest(displayName, bio, request.Language, request.TimeZone, pronouns), cancellationToken);
        return (await users.GetProfileAsync(userId, cancellationToken))!;
    }

    public async Task<PreferencesDto> GetPreferencesAsync(Guid userId, CancellationToken cancellationToken)
    {
        var p = await LoadPreferencesAsync(userId, cancellationToken);
        return new PreferencesDto(p.Theme, p.Accent, p.Density, p.SidebarCollapsed);
    }

    public async Task<PreferencesDto> UpdatePreferencesAsync(Guid userId, PreferencesDto request, CancellationToken cancellationToken)
    {
        var p = await LoadPreferencesAsync(userId, cancellationToken);
        try
        {
            p.Update(request.Theme, request.Accent, request.Density, request.SidebarCollapsed);
        }
        catch (ArgumentException e)
        {
            throw new ValidationException(new Dictionary<string, string[]> { [e.ParamName ?? "preferences"] = ["Choose one of the options shown"] });
        }

        await db.SaveChangesAsync(cancellationToken);
        return new PreferencesDto(p.Theme, p.Accent, p.Density, p.SidebarCollapsed);
    }

    public async Task<NotificationPreferencesDto> GetNotificationPreferencesAsync(Guid userId, CancellationToken cancellationToken)
    {
        var cells = await db.NotificationPreferences.AsNoTracking().Where(n => n.UserId == userId).ToListAsync(cancellationToken);
        var p = await LoadPreferencesAsync(userId, cancellationToken);
        bool Cell(string evt, string channel) => cells.Any(c => c.EventType == evt && c.Channel == channel && c.Enabled);
        return new NotificationPreferencesDto(
            [.. NotificationEvents.All.Select(e => new NotificationRowDto(e, Cell(e, NotificationChannels.InApp), Cell(e, NotificationChannels.Email), Cell(e, NotificationChannels.DiscordDm)))],
            p.QuietHoursEnabled,
            p.QuietHoursStart.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture),
            p.QuietHoursEnd.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture),
            await RecipientsAsync(p.DmRecipientIds, cancellationToken));
    }

    public async Task<NotificationPreferencesDto> UpdateNotificationPreferencesAsync(Guid userId, UpdateNotificationPreferencesRequest request, CancellationToken cancellationToken)
    {
        var rows = request.Events ?? [];
        var p = await LoadPreferencesAsync(userId, cancellationToken);
        var recipients = request.DmRecipientIds?.Distinct().ToList();
        var added = recipients?.Except(p.DmRecipientIds).ToList() ?? [];
        var known = await db.CommunityMembers.CountAsync(m => m.DiscordUserId != null && m.LeftDiscordAt == null && added.Contains(m.DiscordUserId), cancellationToken);
        new FieldErrors()
            .Check(rows.Count == NotificationEvents.All.Count && rows.All(r => NotificationEvents.All.Contains(r.Event)), "events", "Send all eight events")
            // There is no email in v1 (D18b): the column is shown but disabled.
            .Check(rows.All(r => !r.Email), "email", "Email notifications are not available yet")
            .Check(recipients is null || recipients.Count <= UserPreferences.MaxDmRecipients, "dmRecipientIds", "Choose at most 2 people")
            .Check(known == added.Count, "dmRecipientIds", "Choose someone who is in the Discord server")
            .ThrowIfAny();

        var cells = await db.NotificationPreferences.Where(n => n.UserId == userId).ToListAsync(cancellationToken);
        foreach (var row in rows)
        {
            foreach (var cell in cells.Where(c => c.EventType == row.Event))
            {
                cell.Enabled = cell.Channel switch
                {
                    NotificationChannels.InApp => row.InApp,
                    NotificationChannels.DiscordDm => row.DiscordDm,
                    _ => false,
                };
            }
        }

        p.SetQuietHours(request.QuietHoursEnabled);
        if (recipients is not null)
        {
            p.SetDmRecipients(recipients);
        }

        await db.SaveChangesAsync(cancellationToken);
        return await GetNotificationPreferencesAsync(userId, cancellationToken);
    }

    /// <summary>D33: server members the DMs can go to, matching the search.</summary>
    public async Task<IReadOnlyList<DmRecipientDto>> DmCandidatesAsync(string? q, CancellationToken cancellationToken)
    {
        var members = Community.MemberService.Search(db.CommunityMembers.AsNoTracking().Where(m => m.DiscordUserId != null), q);
        return [.. (await members.OrderBy(m => m.DiscordUsername).Take(20).ToListAsync(cancellationToken)).Select(m => new DmRecipientDto(m.DiscordUserId!, m.DiscordUsername ?? m.Name))];
    }

    private async Task<IReadOnlyList<DmRecipientDto>> RecipientsAsync(List<string> ids, CancellationToken cancellationToken)
    {
        var names = await db.CommunityMembers.AsNoTracking().Where(m => m.DiscordUserId != null && ids.Contains(m.DiscordUserId))
            .ToDictionaryAsync(m => m.DiscordUserId!, m => m.DiscordUsername ?? m.Name, cancellationToken);
        return [.. ids.Select(id => new DmRecipientDto(id, names.GetValueOrDefault(id, "Unknown member")))];
    }

    private async Task<UserPreferences> LoadPreferencesAsync(Guid userId, CancellationToken cancellationToken)
    {
        var p = await db.UserPreferences.SingleOrDefaultAsync(x => x.UserId == userId, cancellationToken);
        if (p is null)
        {
            p = UserPreferences.CreateDefault(userId);
            db.UserPreferences.Add(p);
        }

        return p;
    }
}
