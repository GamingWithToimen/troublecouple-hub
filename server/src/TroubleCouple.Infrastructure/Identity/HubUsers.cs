using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TroubleCouple.Application.Auth;
using TroubleCouple.Application.Me;
using TroubleCouple.Domain.Users;
using TroubleCouple.Infrastructure.Persistence;

namespace TroubleCouple.Infrastructure.Identity;

/// <summary>User accounts on ASP.NET Core Identity: external Twitch login only, no passwords (ADR-004).</summary>
public sealed class HubUsers(UserManager<User> userManager, AppDbContext db) : IHubUsers
{
    public const string TwitchProvider = "Twitch";

    public async Task<IReadOnlyList<HubUser>> ListAsync(CancellationToken cancellationToken) =>
        [.. (await db.Users.AsNoTracking().OrderBy(u => u.CreatedAt).ToListAsync(cancellationToken)).Select(ToHubUser)];

    public async Task<ProfileDto?> GetProfileAsync(Guid userId, CancellationToken cancellationToken)
    {
        var u = await db.Users.AsNoTracking().SingleOrDefaultAsync(x => x.Id == userId, cancellationToken);
        return u is null ? null : new ProfileDto(u.DisplayName, u.TwitchLogin, u.TwitchAvatarUrl, u.Bio, u.Language, u.TimeZone, u.Pronouns);
    }

    public async Task UpdateProfileAsync(Guid userId, UpdateProfileRequest profile, CancellationToken cancellationToken)
    {
        var u = await db.Users.SingleAsync(x => x.Id == userId, cancellationToken);
        u.DisplayName = profile.DisplayName!;
        u.Bio = profile.Bio ?? string.Empty;
        u.Language = profile.Language!;
        u.TimeZone = profile.TimeZone!;
        u.Pronouns = profile.Pronouns;
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<HubUser?> FindByIdAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == userId, cancellationToken);
        return user is null ? null : ToHubUser(user);
    }

    public async Task<HubUser?> FindByTwitchIdAsync(string twitchUserId, CancellationToken cancellationToken)
    {
        var user = await userManager.FindByLoginAsync(TwitchProvider, twitchUserId);
        return user is null ? null : ToHubUser(user);
    }

    public async Task<HubUser> CreateOwnerAsync(TwitchLogin login, CancellationToken cancellationToken)
    {
        var displayName = login.DisplayName.Trim();
        var user = new User
        {
            UserName = login.Login,
            DisplayName = displayName.Length > User.DisplayNameMaxLength ? displayName[..User.DisplayNameMaxLength] : displayName,
            TeamRole = TeamRoles.Owner,
            TwitchLogin = login.Login,
            TwitchAvatarUrl = login.AvatarUrl,
        };

        Check(await userManager.CreateAsync(user));
        Check(await userManager.AddLoginAsync(user, new UserLoginInfo(TwitchProvider, login.TwitchUserId, TwitchProvider)));
        Check(await userManager.AddToRoleAsync(user, TeamRoles.Owner));

        db.UserPreferences.Add(UserPreferences.CreateDefault(user.Id));
        db.NotificationPreferences.AddRange(NotificationPreference.DefaultsFor(user.Id));
        await db.SaveChangesAsync(cancellationToken);
        return ToHubUser(user);
    }

    public async Task RecordSignInAsync(Guid userId, TwitchLogin login, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var user = await db.Users.SingleAsync(u => u.Id == userId, cancellationToken);
        user.TwitchLogin = login.Login;
        user.TwitchAvatarUrl = login.AvatarUrl;
        user.LastSignInAt = now;
        await db.SaveChangesAsync(cancellationToken);
    }

    private static HubUser ToHubUser(User u) => new(u.Id, u.DisplayName, u.TwitchLogin, u.TwitchAvatarUrl, u.TeamRole);

    private static void Check(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException("Creating the user failed: " + string.Join("; ", result.Errors.Select(e => e.Description)));
        }
    }
}
