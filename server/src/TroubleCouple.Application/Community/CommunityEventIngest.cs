using System.Text.Json;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Application.Notifications;
using TroubleCouple.Domain.Community;

namespace TroubleCouple.Application.Community;

/// <summary>EventSub notifications that change members or add activity (integrations.md §1.3). Chat text is never stored (D17).</summary>
public sealed class CommunityEventIngest(IAppDbContext db, ILiveNotifier notifier, TimeProvider clock)
{
    public static readonly IReadOnlyList<string> Types =
    [
        "channel.follow", "channel.subscribe", "channel.subscription.message", "channel.subscription.gift", "channel.raid",
        "channel.vip.add", "channel.vip.remove", "channel.moderator.add", "channel.moderator.remove",
    ];

    /// <summary>Returns false when the event is not community activity (an outgoing raid), so the caller handles it.</summary>
    public async Task<bool> HandleAsync(string subscriptionType, JsonElement e, string messageId, CancellationToken cancellationToken)
    {
        var handled = false;
        await CommunityMembers.SaveRetryingConflictAsync(db, async ct => handled = await HandleOnceAsync(subscriptionType, e, messageId, ct), cancellationToken);
        return handled;
    }

    private async Task<bool> HandleOnceAsync(string subscriptionType, JsonElement e, string messageId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var broadcaster = await CommunityMembers.BroadcasterIdAsync(db, cancellationToken);
        ActivityEvent? activity = null;
        NotificationDraft? notification = null;
        switch (subscriptionType)
        {
            case "channel.follow":
                {
                    var at = Time(e, "followed_at") ?? now;
                    var m = await UserAsync(e, "user", now, cancellationToken);
                    m.SetFollowed(at);
                    m.Seen(at);
                    activity = ActivityEvent.Create(ActivityTypes.Follow, m.Id, m.Name, null, at, messageId);
                    notification = new NotificationDraft("new_follower", "heart", [new(m.Name, true), new(" followed", false)], $"/community?member={m.Id}", $"follow:{messageId}");
                    break;
                }

            case "channel.subscribe":
                {
                    var m = await UserAsync(e, "user", now, cancellationToken);
                    var tier = Text(e, "tier") ?? "1000";
                    m.SetSubscription(true, tier, 1);
                    if (!Bool(e, "is_gift"))
                    {
                        activity = ActivityEvent.Create(ActivityTypes.Subscribe, m.Id, m.Name, Json(new { tier }), now, messageId);
                        notification = Subscriber(m.Name, " subscribed", messageId);
                    }

                    break;
                }

            case "channel.subscription.message":
                {
                    var m = await UserAsync(e, "user", now, cancellationToken);
                    var months = Int(e, "cumulative_months");
                    var tier = Text(e, "tier") ?? "1000";
                    m.SetSubscription(true, tier, months);
                    activity = ActivityEvent.Create(ActivityTypes.Resubscribe, m.Id, m.Name, Json(new { months, tier }), now, messageId);
                    notification = Subscriber(m.Name, $" resubscribed ({months} month{(months == 1 ? "" : "s")})", messageId);
                    break;
                }

            case "channel.subscription.gift":
                {
                    var anonymous = Bool(e, "is_anonymous") || Text(e, "user_id") is null;
                    var m = anonymous ? null : await UserAsync(e, "user", now, cancellationToken);
                    activity = ActivityEvent.Create(ActivityTypes.GiftSubs, m?.Id, m?.Name ?? "Anonymous", Json(new { count = Int(e, "total"), tier = Text(e, "tier") ?? "1000" }), now, messageId);
                    notification = Subscriber(m?.Name ?? "Anonymous", Int(e, "total") == 1 ? " gifted 1 sub" : $" gifted {Int(e, "total")} subs", messageId);
                    break;
                }

            case "channel.raid":
                {
                    // Only raids into the channel are community activity; outgoing raids go to Discord (Phase 7).
                    if (broadcaster is null || Text(e, "to_broadcaster_user_id") != broadcaster)
                    {
                        return false;
                    }

                    var m = await UserAsync(e, "from_broadcaster_user", now, cancellationToken);
                    activity = ActivityEvent.Create(ActivityTypes.Raid, m.Id, m.Name, Json(new { viewers = Int(e, "viewers") }), now, messageId);
                    break;
                }

            case "channel.vip.add" or "channel.vip.remove":
                (await UserAsync(e, "user", now, cancellationToken)).SetVip(subscriptionType.EndsWith(".add", StringComparison.Ordinal));
                break;
            case "channel.moderator.add" or "channel.moderator.remove":
                (await UserAsync(e, "user", now, cancellationToken)).SetModerator(subscriptionType.EndsWith(".add", StringComparison.Ordinal));
                break;
            default:
                return false;
        }

        if (activity is not null)
        {
            await CommunityMembers.AddActivityAsync(db, activity, cancellationToken);
        }

        if (notification is not null)
        {
            await NotificationService.RaiseAsync(db, now, notification, cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        await notifier.CommunityChangedAsync(cancellationToken);
        return true;
    }

    private Task<CommunityMember> UserAsync(JsonElement e, string prefix, DateTimeOffset now, CancellationToken cancellationToken) =>
        CommunityMembers.TwitchAsync(db, Text(e, $"{prefix}_id") ?? throw new InvalidOperationException($"{prefix}_id is missing"), Text(e, $"{prefix}_login"), Text(e, $"{prefix}_name"), now, cancellationToken);

    private static NotificationDraft Subscriber(string name, string what, string messageId) =>
        new("new_subscriber", "star", [new(name, true), new(what, false)], "/community", $"sub:{messageId}");

    private static string Json(object data) => JsonSerializer.Serialize(data);

    private static string? Text(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static int Int(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : 0;

    private static bool Bool(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    private static DateTimeOffset? Time(JsonElement e, string name) => Text(e, name) is { } s && DateTimeOffset.TryParse(s, System.Globalization.CultureInfo.InvariantCulture, out var t) ? t : null;
}
