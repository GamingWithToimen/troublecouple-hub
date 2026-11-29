namespace TroubleCouple.Application.Abstractions;

public sealed record TwitchCategory(string Id, string Name, string BoxArtUrl);

/// <summary>One schedule segment. Description and tags are hub-only (decision D8).</summary>
public sealed record TwitchSegment(DateTimeOffset StartsAt, int DurationMin, string Title, string? CategoryId);

/// <summary>A past broadcast (VOD, type archive). Twitch does not say which game was played.</summary>
/// <summary>A Helix clip. <paramref name="Duration"/> is in seconds with decimals, as Twitch sends it.</summary>
public sealed record TwitchClip(string Id, string Title, string CreatorName, string? GameId, string? VideoId, DateTimeOffset CreatedAt, double Duration, int ViewCount, string ThumbnailUrl, string Url);

/// <summary>A Helix video of type highlight; the thumbnail template is already sized.</summary>
public sealed record TwitchHighlight(string Id, string Title, DateTimeOffset CreatedAt, int DurationSec, int ViewCount, string ThumbnailUrl, string Url);

/// <summary>Twitch accepted a clip; it is processed in the background (D29).</summary>
public sealed record TwitchCreatedClip(string Id, string EditUrl);

public sealed record TwitchPastBroadcast(string VideoId, string? StreamId, string Title, DateTimeOffset StartedAt, TimeSpan Length, int ViewCount);

/// <summary>The channel is live (Helix Get Streams).</summary>
public sealed record TwitchLiveStream(string StreamId, string Title, string? CategoryId, string? CategoryName, DateTimeOffset StartedAt, int ViewerCount);

public sealed record TwitchFollower(string UserId, string Login, string Name, DateTimeOffset FollowedAt);

/// <summary>Tier is Twitch's "1000", "2000" or "3000".</summary>
public sealed record TwitchSubscriber(string UserId, string Login, string Name, string Tier);

public sealed record TwitchUserRef(string UserId, string Login, string Name);

/// <summary>A ban; <paramref name="ExpiresAt"/> is set for a timeout.</summary>
public sealed record TwitchBan(string UserId, string Login, string Name, DateTimeOffset CreatedAt, DateTimeOffset? ExpiresAt);

public sealed record TokenValidation(bool Valid, IReadOnlyList<string> Scopes, TimeSpan? ExpiresIn);

public sealed record TwitchCredentials(string BroadcasterId, string AccessToken);

/// <summary>The Helix endpoints the hub uses (integrations.md §1.4–1.5). Writes go through the outbox, never from a request.</summary>
public interface ITwitchApi
{
    Task<IReadOnlyList<TwitchCategory>> SearchCategoriesAsync(string query, CancellationToken cancellationToken);

    /// <summary>Creates a non-recurring segment in Europe/Amsterdam and returns its id.</summary>
    Task<string> CreateSegmentAsync(TwitchSegment segment, CancellationToken cancellationToken);

    Task UpdateSegmentAsync(string segmentId, TwitchSegment segment, CancellationToken cancellationToken);

    Task CancelSegmentAsync(string segmentId, CancellationToken cancellationToken);

    Task DeleteSegmentAsync(string segmentId, CancellationToken cancellationToken);

    /// <summary>The channel's past broadcasts Twitch still keeps (7 days for Affiliates), newest first.</summary>
    Task<IReadOnlyList<TwitchPastBroadcast>> GetPastBroadcastsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// The channel's clips made since <paramref name="startedAt"/>, all pages. Without a date Twitch returns the whole
    /// channel, most viewed first (up to about 1,000 clips).
    /// </summary>
    Task<IReadOnlyList<TwitchClip>> GetClipsAsync(DateTimeOffset? startedAt, CancellationToken cancellationToken);

    /// <summary>Clips by id, 100 per request; ids Twitch no longer knows are simply missing from the result.</summary>
    Task<IReadOnlyList<TwitchClip>> GetClipsByIdAsync(IReadOnlyList<string> ids, CancellationToken cancellationToken);

    Task<IReadOnlyList<TwitchHighlight>> GetHighlightsAsync(CancellationToken cancellationToken);

    /// <summary>Clips the last 30 seconds of the live stream (D29); needs <c>clips:edit</c>.</summary>
    Task<TwitchCreatedClip> CreateClipAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Clips a past broadcast (D30, Twitch's Create Clip From VOD, open beta). <paramref name="vodOffset"/> is where the
    /// clip ends, in seconds into the recording; it starts <paramref name="duration"/> seconds earlier.
    /// </summary>
    Task<TwitchCreatedClip> CreateClipFromVodAsync(string vodId, int vodOffset, double duration, string title, CancellationToken cancellationToken);

    /// <summary>Deletes videos (highlights) on Twitch; needs <c>channel:manage:videos</c> (decision D6).</summary>
    Task DeleteVideosAsync(IReadOnlyList<string> videoIds, CancellationToken cancellationToken);

    /// <summary>Null when the channel is offline.</summary>
    Task<TwitchLiveStream?> GetLiveStreamAsync(CancellationToken cancellationToken);

    Task<int> GetFollowerTotalAsync(CancellationToken cancellationToken);

    Task<int> GetSubscriberTotalAsync(CancellationToken cancellationToken);

    // Community (Phase 8): reads follow the cursor; the broadcaster acts as the moderator.
    Task<IReadOnlyList<TwitchFollower>> GetFollowersAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<TwitchSubscriber>> GetSubscribersAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<TwitchUserRef>> GetVipsAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<TwitchUserRef>> GetModeratorsAsync(CancellationToken cancellationToken);

    /// <summary>Permanent bans only; timeouts are left out.</summary>
    Task<IReadOnlyList<TwitchBan>> GetBannedAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<TwitchUserRef>> GetChattersAsync(CancellationToken cancellationToken);

    /// <summary>Allow or deny a message AutoMod held. These moderation writes are called directly: a hold expires within minutes.</summary>
    Task ResolveAutoModAsync(string messageId, bool allow, CancellationToken cancellationToken);

    /// <summary>A ban, or a timeout when <paramref name="durationSec"/> is set.</summary>
    Task BanAsync(string userId, int? durationSec, string reason, CancellationToken cancellationToken);

    Task UnbanAsync(string userId, CancellationToken cancellationToken);

    Task AddVipAsync(string userId, CancellationToken cancellationToken);

    Task RemoveVipAsync(string userId, CancellationToken cancellationToken);

    Task<TwitchCategory?> GetCategoryAsync(string twitchCategoryId, CancellationToken cancellationToken);

    /// <summary>Subscribes the EventSub WebSocket session to an event; an existing subscription is fine.</summary>
    Task CreateEventSubSubscriptionAsync(string type, string version, IReadOnlyDictionary<string, string> condition, string sessionId, CancellationToken cancellationToken);

    Task<TokenValidation> ValidateAsync(CancellationToken cancellationToken);

    /// <summary>Revokes a specific token; used after Disconnect (D16), when the integration no longer hands one out.</summary>
    Task RevokeAsync(string accessToken, CancellationToken cancellationToken);
}

/// <summary>The broadcaster token, decrypted only for the call that needs it (D24).</summary>
public interface ITwitchTokens
{
    /// <exception cref="TwitchNotConnectedException">Twitch is not connected (disconnected, in error, or no token).</exception>
    Task<TwitchCredentials> GetAsync(CancellationToken cancellationToken);

    /// <summary>Uses the refresh token and stores the new tokens; marks the integration invalid when that fails.</summary>
    Task<TwitchCredentials> RefreshAsync(CancellationToken cancellationToken);

    /// <summary>Sets the integration to <c>error</c> with a reason shown on the card and the banner.</summary>
    Task MarkInvalidAsync(string message, CancellationToken cancellationToken);
}

/// <summary>Twitch answered with an error. Server errors, rate limits and timeouts are worth retrying.</summary>
public sealed class TwitchApiException(int status, string message) : Exception(message)
{
    public int Status { get; } = status;

    public bool IsTransient => Status is 0 or 408 or 429 or >= 500;
}

/// <summary>Twitch is not connected or its token can no longer be used: the owner has to reconnect.</summary>
public sealed class TwitchNotConnectedException(string message) : Exception(message);
