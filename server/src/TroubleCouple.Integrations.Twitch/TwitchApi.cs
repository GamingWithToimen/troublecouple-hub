using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using TroubleCouple.Application.Abstractions;

namespace TroubleCouple.Integrations.Twitch;

/// <summary>A thin Helix client (architecture.md §3): only the endpoints we use, no SDK.</summary>
public sealed class TwitchApi(HttpClient http, ITwitchTokens tokens, IOptions<TwitchOptions> options) : ITwitchApi
{
    public const string TimeZone = "Europe/Amsterdam";
    private const string Expired = "Twitch sign-in expired";

    public async Task<IReadOnlyList<TwitchCategory>> SearchCategoriesAsync(string query, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(_ => new HttpRequestMessage(HttpMethod.Get, $"search/categories?query={Uri.EscapeDataString(query)}&first=20"), cancellationToken);
        var page = await response.Content.ReadFromJsonAsync<Page<CategoryJson>>(cancellationToken);
        return [.. (page?.Data ?? []).Select(c => new TwitchCategory(c.Id, c.Name, c.BoxArtUrl.Replace("{width}", "285").Replace("{height}", "380")))];
    }

    public async Task<string> CreateSegmentAsync(TwitchSegment segment, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(b => new HttpRequestMessage(HttpMethod.Post, $"schedule/segment?broadcaster_id={b}")
        {
            Content = JsonContent.Create(new Dictionary<string, object?>
            {
                ["start_time"] = Rfc3339(segment.StartsAt),
                ["timezone"] = TimeZone,
                ["duration"] = segment.DurationMin.ToString(CultureInfo.InvariantCulture),
                ["is_recurring"] = false,
                ["category_id"] = segment.CategoryId,
                ["title"] = segment.Title,
            }),
        }, cancellationToken);
        var body = await response.Content.ReadFromJsonAsync<ScheduleJson>(cancellationToken);
        return body?.Data?.Segments?.FirstOrDefault()?.Id ?? throw new TwitchApiException(502, "Twitch did not return the new segment");
    }

    public async Task UpdateSegmentAsync(string segmentId, TwitchSegment segment, CancellationToken cancellationToken)
    {
        using var _ = await SendAsync(b => Patch(b, segmentId, new Dictionary<string, object?>
        {
            ["start_time"] = Rfc3339(segment.StartsAt),
            ["timezone"] = TimeZone,
            ["duration"] = segment.DurationMin.ToString(CultureInfo.InvariantCulture),
            ["category_id"] = segment.CategoryId,
            ["title"] = segment.Title,
            ["is_canceled"] = false,
        }), cancellationToken);
    }

    public async Task CancelSegmentAsync(string segmentId, CancellationToken cancellationToken)
    {
        using var _ = await SendAsync(b => Patch(b, segmentId, new Dictionary<string, object?> { ["is_canceled"] = true }), cancellationToken);
    }

    public async Task DeleteSegmentAsync(string segmentId, CancellationToken cancellationToken)
    {
        using var _ = await SendAsync(b => new HttpRequestMessage(HttpMethod.Delete, $"schedule/segment?broadcaster_id={b}&id={Uri.EscapeDataString(segmentId)}"), cancellationToken);
    }

    public async Task<IReadOnlyList<TwitchPastBroadcast>> GetPastBroadcastsAsync(CancellationToken cancellationToken)
    {
        using var response = await SendAsync(b => new HttpRequestMessage(HttpMethod.Get, $"videos?user_id={b}&type=archive&first=100"), cancellationToken);
        var page = await response.Content.ReadFromJsonAsync<Page<VideoJson>>(cancellationToken);
        return [.. (page?.Data ?? []).Select(v => new TwitchPastBroadcast(v.Id, string.IsNullOrEmpty(v.StreamId) ? null : v.StreamId, v.Title ?? string.Empty, v.CreatedAt, ParseDuration(v.Duration), v.ViewCount))];
    }

    public async Task<IReadOnlyList<TwitchClip>> GetClipsAsync(DateTimeOffset? startedAt, CancellationToken cancellationToken)
    {
        var since = startedAt is { } from
            ? $"&started_at={Uri.EscapeDataString(from.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture))}"
            : string.Empty;
        var clips = new List<TwitchClip>();
        string? cursor = null;
        do
        {
            var after = cursor is null ? string.Empty : $"&after={Uri.EscapeDataString(cursor)}";
            using var response = await SendAsync(b => new HttpRequestMessage(HttpMethod.Get, $"clips?broadcaster_id={b}{since}&first=100{after}"), cancellationToken);
            var page = await response.Content.ReadFromJsonAsync<CursorPage<ClipJson>>(cancellationToken);
            clips.AddRange((page?.Data ?? []).Select(ToClip));
            cursor = page?.Pagination?.Cursor is { Length: > 0 } next ? next : null;
        }
        while (cursor is not null);

        return clips;
    }

    public async Task<IReadOnlyList<TwitchClip>> GetClipsByIdAsync(IReadOnlyList<string> ids, CancellationToken cancellationToken)
    {
        var clips = new List<TwitchClip>();
        foreach (var chunk in ids.Chunk(100))
        {
            var query = string.Join("&", chunk.Select(id => $"id={Uri.EscapeDataString(id)}"));
            using var response = await SendAsync(_ => new HttpRequestMessage(HttpMethod.Get, $"clips?{query}"), cancellationToken);
            var page = await response.Content.ReadFromJsonAsync<CursorPage<ClipJson>>(cancellationToken);
            clips.AddRange((page?.Data ?? []).Select(ToClip));
        }

        return clips;
    }

    public async Task<IReadOnlyList<TwitchHighlight>> GetHighlightsAsync(CancellationToken cancellationToken)
    {
        using var response = await SendAsync(b => new HttpRequestMessage(HttpMethod.Get, $"videos?user_id={b}&type=highlight&first=100"), cancellationToken);
        var page = await response.Content.ReadFromJsonAsync<Page<VideoJson>>(cancellationToken);
        return [.. (page?.Data ?? []).Select(v => new TwitchHighlight(
            v.Id, v.Title ?? string.Empty, v.CreatedAt, (int)ParseDuration(v.Duration).TotalSeconds, v.ViewCount,
            (v.ThumbnailUrl ?? string.Empty).Replace("%{width}", "480", StringComparison.Ordinal).Replace("%{height}", "272", StringComparison.Ordinal),
            v.Url ?? string.Empty))];
    }

    public async Task<TwitchCreatedClip> CreateClipAsync(CancellationToken cancellationToken)
    {
        using var response = await SendAsync(b => new HttpRequestMessage(HttpMethod.Post, $"clips?broadcaster_id={b}"), cancellationToken);
        var page = await response.Content.ReadFromJsonAsync<Page<CreatedClipJson>>(cancellationToken);
        var created = page?.Data?.FirstOrDefault() ?? throw new TwitchApiException(502, "Twitch did not return the clip");
        return new TwitchCreatedClip(created.Id, created.EditUrl ?? string.Empty);
    }

    public async Task<TwitchCreatedClip> CreateClipFromVodAsync(string vodId, int vodOffset, double duration, string title, CancellationToken cancellationToken)
    {
        var query = string.Create(CultureInfo.InvariantCulture,
            $"vod_id={Uri.EscapeDataString(vodId)}&vod_offset={vodOffset}&duration={duration:0.#}&title={Uri.EscapeDataString(title)}");
        using var response = await SendAsync(b => new HttpRequestMessage(HttpMethod.Post, $"videos/clips?broadcaster_id={b}&editor_id={b}&{query}"), cancellationToken);
        var page = await response.Content.ReadFromJsonAsync<Page<CreatedClipJson>>(cancellationToken);
        var created = page?.Data?.FirstOrDefault() ?? throw new TwitchApiException(502, "Twitch did not return the clip");
        return new TwitchCreatedClip(created.Id, created.EditUrl ?? string.Empty);
    }

    public async Task DeleteVideosAsync(IReadOnlyList<string> videoIds, CancellationToken cancellationToken)
    {
        var query = string.Join("&", videoIds.Select(id => $"id={Uri.EscapeDataString(id)}"));
        using var _ = await SendAsync(_ => new HttpRequestMessage(HttpMethod.Delete, $"videos?{query}"), cancellationToken);
    }

    private static TwitchClip ToClip(ClipJson c) =>
        new(c.Id, c.Title ?? string.Empty, c.CreatorName ?? string.Empty, string.IsNullOrEmpty(c.GameId) ? null : c.GameId,
            string.IsNullOrEmpty(c.VideoId) ? null : c.VideoId, c.CreatedAt, c.Duration, c.ViewCount, c.ThumbnailUrl ?? string.Empty, c.Url ?? string.Empty);

    /// <summary>Twitch writes durations like "3h15m2s".</summary>
    private static TimeSpan ParseDuration(string? value)
    {
        var total = TimeSpan.Zero;
        var number = 0;
        foreach (var ch in value ?? string.Empty)
        {
            if (char.IsAsciiDigit(ch))
            {
                number = (number * 10) + (ch - '0');
                continue;
            }

            total += ch switch
            {
                'h' => TimeSpan.FromHours(number),
                'm' => TimeSpan.FromMinutes(number),
                's' => TimeSpan.FromSeconds(number),
                _ => TimeSpan.Zero,
            };
            number = 0;
        }

        return total;
    }

    public async Task<TwitchLiveStream?> GetLiveStreamAsync(CancellationToken cancellationToken)
    {
        using var response = await SendAsync(b => new HttpRequestMessage(HttpMethod.Get, $"streams?user_id={b}"), cancellationToken);
        var s = (await response.Content.ReadFromJsonAsync<Page<LiveJson>>(cancellationToken))?.Data?.FirstOrDefault();
        return s is null ? null : new TwitchLiveStream(s.Id, s.Title ?? string.Empty, string.IsNullOrEmpty(s.GameId) ? null : s.GameId, s.GameName, s.StartedAt, s.ViewerCount);
    }

    public async Task<int> GetFollowerTotalAsync(CancellationToken cancellationToken)
    {
        using var response = await SendAsync(b => new HttpRequestMessage(HttpMethod.Get, $"channels/followers?broadcaster_id={b}&first=1"), cancellationToken);
        return (await response.Content.ReadFromJsonAsync<TotalJson>(cancellationToken))?.Total ?? 0;
    }

    public async Task<int> GetSubscriberTotalAsync(CancellationToken cancellationToken)
    {
        using var response = await SendAsync(b => new HttpRequestMessage(HttpMethod.Get, $"subscriptions?broadcaster_id={b}&first=1"), cancellationToken);
        return (await response.Content.ReadFromJsonAsync<TotalJson>(cancellationToken))?.Total ?? 0;
    }

    private static readonly JsonSerializerOptions OmitNulls = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    public async Task<IReadOnlyList<TwitchFollower>> GetFollowersAsync(CancellationToken cancellationToken) =>
        [.. (await PagesAsync<UserJson>(b => $"channels/followers?broadcaster_id={b}&first=100", cancellationToken))
            .Select(u => new TwitchFollower(u.UserId, u.UserLogin, u.UserName, u.FollowedAt ?? DateTimeOffset.MinValue))];

    public async Task<IReadOnlyList<TwitchSubscriber>> GetSubscribersAsync(CancellationToken cancellationToken) =>
        [.. (await PagesAsync<UserJson>(b => $"subscriptions?broadcaster_id={b}&first=100", cancellationToken))
            .Select(u => new TwitchSubscriber(u.UserId, u.UserLogin, u.UserName, u.Tier ?? "1000"))];

    public async Task<IReadOnlyList<TwitchUserRef>> GetVipsAsync(CancellationToken cancellationToken) =>
        Refs(await PagesAsync<UserJson>(b => $"channels/vips?broadcaster_id={b}&first=100", cancellationToken));

    public async Task<IReadOnlyList<TwitchUserRef>> GetModeratorsAsync(CancellationToken cancellationToken) =>
        Refs(await PagesAsync<UserJson>(b => $"moderation/moderators?broadcaster_id={b}&first=100", cancellationToken));

    public async Task<IReadOnlyList<TwitchBan>> GetBannedAsync(CancellationToken cancellationToken) =>
        [.. (await PagesAsync<UserJson>(b => $"moderation/banned?broadcaster_id={b}&first=100", cancellationToken))
            .Where(u => string.IsNullOrEmpty(u.ExpiresAt))
            .Select(u => new TwitchBan(u.UserId, u.UserLogin, u.UserName, u.CreatedAt ?? DateTimeOffset.MinValue, null))];

    public async Task<IReadOnlyList<TwitchUserRef>> GetChattersAsync(CancellationToken cancellationToken) =>
        Refs(await PagesAsync<UserJson>(b => $"chat/chatters?broadcaster_id={b}&moderator_id={b}&first=1000", cancellationToken));

    public async Task ResolveAutoModAsync(string messageId, bool allow, CancellationToken cancellationToken)
    {
        using var _ = await SendAsync(b => new HttpRequestMessage(HttpMethod.Post, "moderation/automod/message")
        {
            Content = JsonContent.Create(new { user_id = b, msg_id = messageId, action = allow ? "ALLOW" : "DENY" }),
        }, cancellationToken);
    }

    public async Task BanAsync(string userId, int? durationSec, string reason, CancellationToken cancellationToken)
    {
        using var _ = await SendAsync(b => new HttpRequestMessage(HttpMethod.Post, $"moderation/bans?broadcaster_id={b}&moderator_id={b}")
        {
            Content = JsonContent.Create(new BanBody(new BanData(userId, durationSec, reason)), options: OmitNulls),
        }, cancellationToken);
    }

    public async Task UnbanAsync(string userId, CancellationToken cancellationToken)
    {
        using var _ = await SendAsync(b => new HttpRequestMessage(HttpMethod.Delete, $"moderation/bans?broadcaster_id={b}&moderator_id={b}&user_id={Uri.EscapeDataString(userId)}"), cancellationToken);
    }

    public async Task AddVipAsync(string userId, CancellationToken cancellationToken)
    {
        using var _ = await SendAsync(b => new HttpRequestMessage(HttpMethod.Post, $"channels/vips?broadcaster_id={b}&user_id={Uri.EscapeDataString(userId)}"), cancellationToken);
    }

    public async Task RemoveVipAsync(string userId, CancellationToken cancellationToken)
    {
        using var _ = await SendAsync(b => new HttpRequestMessage(HttpMethod.Delete, $"channels/vips?broadcaster_id={b}&user_id={Uri.EscapeDataString(userId)}"), cancellationToken);
    }

    private static List<TwitchUserRef> Refs(List<UserJson> users) => [.. users.Select(u => new TwitchUserRef(u.UserId, u.UserLogin, u.UserName))];

    private async Task<List<T>> PagesAsync<T>(Func<string, string> path, CancellationToken cancellationToken)
    {
        var items = new List<T>();
        string? cursor = null;
        do
        {
            var after = cursor is null ? string.Empty : $"&after={Uri.EscapeDataString(cursor)}";
            using var response = await SendAsync(b => new HttpRequestMessage(HttpMethod.Get, path(b) + after), cancellationToken);
            var page = await response.Content.ReadFromJsonAsync<CursorPage<T>>(cancellationToken);
            items.AddRange(page?.Data ?? []);
            cursor = page?.Pagination?.Cursor is { Length: > 0 } next ? next : null;
        }
        while (cursor is not null);

        return items;
    }

    public async Task<TwitchCategory?> GetCategoryAsync(string twitchCategoryId, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(_ => new HttpRequestMessage(HttpMethod.Get, $"games?id={Uri.EscapeDataString(twitchCategoryId)}"), cancellationToken);
        var c = (await response.Content.ReadFromJsonAsync<Page<CategoryJson>>(cancellationToken))?.Data?.FirstOrDefault();
        return c is null ? null : new TwitchCategory(c.Id, c.Name, c.BoxArtUrl.Replace("{width}", "285").Replace("{height}", "380"));
    }

    public async Task CreateEventSubSubscriptionAsync(string type, string version, IReadOnlyDictionary<string, string> condition, string sessionId, CancellationToken cancellationToken)
    {
        try
        {
            using var _ = await SendAsync(_ => new HttpRequestMessage(HttpMethod.Post, "eventsub/subscriptions")
            {
                Content = JsonContent.Create(new
                {
                    type,
                    version,
                    condition,
                    transport = new { method = "websocket", session_id = sessionId },
                }),
            }, cancellationToken);
        }
        catch (TwitchApiException e) when (e.Status == (int)HttpStatusCode.Conflict)
        {
            // Already subscribed on this session.
        }
    }

    public async Task<TokenValidation> ValidateAsync(CancellationToken cancellationToken)
    {
        var credentials = await tokens.GetAsync(cancellationToken);
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://id.twitch.tv/oauth2/validate");
        request.Headers.Authorization = new AuthenticationHeaderValue("OAuth", credentials.AccessToken);
        using var response = await http.SendAsync(request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            return new TokenValidation(false, [], null);
        }

        await EnsureSuccessAsync(response, cancellationToken);
        var body = await response.Content.ReadFromJsonAsync<ValidateJson>(cancellationToken);
        return new TokenValidation(true, body?.Scopes ?? [], body is null ? null : TimeSpan.FromSeconds(body.ExpiresIn));
    }

    public async Task RevokeAsync(string accessToken, CancellationToken cancellationToken)
    {
        using var content = new FormUrlEncodedContent(new Dictionary<string, string> { ["client_id"] = options.Value.ClientId, ["token"] = accessToken });
        using var response = await http.PostAsync(new Uri("https://id.twitch.tv/oauth2/revoke"), content, cancellationToken);
        // 400 "Invalid token" means it is already gone, which is what we wanted.
        if (response.StatusCode != HttpStatusCode.BadRequest)
        {
            await EnsureSuccessAsync(response, cancellationToken);
        }
    }

    /// <summary>Sends with the broadcaster token; on 401 refreshes once and retries, then gives up (integrations.md §5).</summary>
    private async Task<HttpResponseMessage> SendAsync(Func<string, HttpRequestMessage> build, CancellationToken cancellationToken)
    {
        var credentials = await tokens.GetAsync(cancellationToken);
        for (var attempt = 0; ; attempt++)
        {
            using var request = build(credentials.BroadcasterId);
            request.Headers.Add("Client-Id", options.Value.ClientId);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", credentials.AccessToken);
            HttpResponseMessage response;
            try
            {
                response = await http.SendAsync(request, cancellationToken);
            }
            catch (HttpRequestException e)
            {
                throw new TwitchApiException(0, $"Could not reach Twitch: {e.Message}");
            }
            catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new TwitchApiException(0, "Twitch did not answer in time");
            }

            if (response.StatusCode != HttpStatusCode.Unauthorized)
            {
                await EnsureSuccessAsync(response, cancellationToken);
                return response;
            }

            response.Dispose();
            if (attempt == 1)
            {
                await tokens.MarkInvalidAsync(Expired, cancellationToken);
                throw new TwitchNotConnectedException(Expired);
            }

            credentials = await tokens.RefreshAsync(cancellationToken);
        }
    }

    private static HttpRequestMessage Patch(string broadcasterId, string segmentId, Dictionary<string, object?> body) =>
        new(HttpMethod.Patch, $"schedule/segment?broadcaster_id={broadcasterId}&id={Uri.EscapeDataString(segmentId)}") { Content = JsonContent.Create(body) };

    private static string Rfc3339(DateTimeOffset value) => value.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        string message;
        try
        {
            message = (await response.Content.ReadFromJsonAsync<ErrorJson>(cancellationToken))?.Message ?? response.ReasonPhrase ?? "Twitch error";
        }
        catch (JsonException)
        {
            message = response.ReasonPhrase ?? "Twitch error";
        }

        var status = (int)response.StatusCode;
        response.Dispose();
        throw new TwitchApiException(status, message);
    }

    private sealed record Page<T>([property: JsonPropertyName("data")] List<T>? Data);

    private sealed record CursorPage<T>([property: JsonPropertyName("data")] List<T>? Data, [property: JsonPropertyName("pagination")] PaginationJson? Pagination);

    private sealed record CreatedClipJson([property: JsonPropertyName("id")] string Id, [property: JsonPropertyName("edit_url")] string? EditUrl);

    private sealed record UserJson(
        [property: JsonPropertyName("user_id")] string UserId,
        [property: JsonPropertyName("user_login")] string UserLogin,
        [property: JsonPropertyName("user_name")] string UserName,
        [property: JsonPropertyName("followed_at")] DateTimeOffset? FollowedAt,
        [property: JsonPropertyName("tier")] string? Tier,
        [property: JsonPropertyName("created_at")] DateTimeOffset? CreatedAt,
        [property: JsonPropertyName("expires_at")] string? ExpiresAt);

    private sealed record BanBody([property: JsonPropertyName("data")] BanData Data);

    private sealed record BanData(
        [property: JsonPropertyName("user_id")] string UserId,
        [property: JsonPropertyName("duration")] int? Duration,
        [property: JsonPropertyName("reason")] string Reason);

    private sealed record PaginationJson([property: JsonPropertyName("cursor")] string? Cursor);

    private sealed record ClipJson(
        [property: JsonPropertyName("id")] string Id,
        [property: JsonPropertyName("url")] string? Url,
        [property: JsonPropertyName("creator_name")] string? CreatorName,
        [property: JsonPropertyName("video_id")] string? VideoId,
        [property: JsonPropertyName("game_id")] string? GameId,
        [property: JsonPropertyName("title")] string? Title,
        [property: JsonPropertyName("view_count")] int ViewCount,
        [property: JsonPropertyName("created_at")] DateTimeOffset CreatedAt,
        [property: JsonPropertyName("thumbnail_url")] string? ThumbnailUrl,
        [property: JsonPropertyName("duration")] double Duration);

    private sealed record CategoryJson(
        [property: JsonPropertyName("id")] string Id,
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("box_art_url")] string BoxArtUrl);

    private sealed record LiveJson(
        [property: JsonPropertyName("id")] string Id,
        [property: JsonPropertyName("title")] string? Title,
        [property: JsonPropertyName("game_id")] string? GameId,
        [property: JsonPropertyName("game_name")] string? GameName,
        [property: JsonPropertyName("started_at")] DateTimeOffset StartedAt,
        [property: JsonPropertyName("viewer_count")] int ViewerCount);

    private sealed record TotalJson([property: JsonPropertyName("total")] int Total);

    private sealed record VideoJson(
        [property: JsonPropertyName("id")] string Id,
        [property: JsonPropertyName("stream_id")] string? StreamId,
        [property: JsonPropertyName("title")] string? Title,
        [property: JsonPropertyName("created_at")] DateTimeOffset CreatedAt,
        [property: JsonPropertyName("duration")] string? Duration,
        [property: JsonPropertyName("view_count")] int ViewCount,
        [property: JsonPropertyName("thumbnail_url")] string? ThumbnailUrl = null,
        [property: JsonPropertyName("url")] string? Url = null);

    private sealed record ScheduleJson([property: JsonPropertyName("data")] ScheduleData? Data);

    private sealed record ScheduleData([property: JsonPropertyName("segments")] List<SegmentJson>? Segments);

    private sealed record SegmentJson([property: JsonPropertyName("id")] string Id);

    private sealed record ValidateJson([property: JsonPropertyName("scopes")] List<string>? Scopes, [property: JsonPropertyName("expires_in")] int ExpiresIn);

    private sealed record ErrorJson([property: JsonPropertyName("message")] string? Message);
}
