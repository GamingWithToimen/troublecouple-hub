using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Domain.Discord;

namespace TroubleCouple.Integrations.Discord;

/// <summary>A thin Discord REST v10 client: only the endpoints the hub uses, no SDK (ADR-013).</summary>
public sealed class DiscordApi(HttpClient http, IOptions<DiscordOptions> options) : IDiscordApi
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private static readonly DateTimeOffset DiscordEpoch = new(2015, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public bool IsConfigured => options.Value.IsConfigured;

    public async Task<DiscordGuildInfo> GetGuildAsync(string guildId, CancellationToken cancellationToken)
    {
        var g = await GetAsync<GuildJson>($"guilds/{guildId}?with_counts=true", cancellationToken);
        return new DiscordGuildInfo(
            g.Id, g.Name, g.Icon is null ? null : $"https://cdn.discordapp.com/icons/{g.Id}/{g.Icon}.png", g.PremiumTier, g.PremiumSubscriptionCount ?? 0,
            g.ApproximateMemberCount ?? 0, g.ApproximatePresenceCount ?? 0, CreatedAt(g.Id));
    }

    public async Task<IReadOnlyList<DiscordChannelInfo>> GetChannelsAsync(string guildId, CancellationToken cancellationToken)
    {
        var channels = await GetAsync<List<ChannelJson>>($"guilds/{guildId}/channels", cancellationToken);
        return [.. channels.Select(c => (c, type: ChannelType(c.Type))).Where(x => x.type is not null)
            .Select(x => new DiscordChannelInfo(x.c.Id, x.c.Name ?? string.Empty, x.type!, x.c.ParentId, x.c.Position))];
    }

    public async Task<IReadOnlyList<DiscordRoleInfo>> GetRolesAsync(string guildId, CancellationToken cancellationToken)
    {
        var roles = await GetAsync<List<RoleJson>>($"guilds/{guildId}/roles", cancellationToken);
        return [.. roles.Select(Info)];
    }

    public async Task<IReadOnlyDictionary<string, int>?> GetRoleMemberCountsAsync(string guildId, CancellationToken cancellationToken)
    {
        try
        {
            return await GetAsync<Dictionary<string, int>>($"guilds/{guildId}/roles/member-counts", cancellationToken);
        }
        catch (DiscordApiException e) when (e.Status is 404 or 405)
        {
            return null;
        }
    }

    public async Task<IReadOnlyList<DateTimeOffset>> GetMessageTimesAsync(string channelId, DateTimeOffset after, CancellationToken cancellationToken)
    {
        const int PageSize = 100;
        var cursor = (ulong)Math.Max(0, (after - DiscordEpoch).Ticks / TimeSpan.TicksPerMillisecond) << 22;
        var times = new List<DateTimeOffset>();
        while (true)
        {
            var page = await GetAsync<List<MessageJson>>(
                $"channels/{channelId}/messages?after={cursor.ToString(CultureInfo.InvariantCulture)}&limit={PageSize}", cancellationToken);
            times.AddRange(page.Select(m => m.Timestamp));
            if (page.Count < PageSize)
            {
                return times;
            }

            // Discord answers newest first; the next page starts after the highest id of this one.
            cursor = page.Max(m => ulong.Parse(m.Id, CultureInfo.InvariantCulture));
        }
    }

    public async Task<IReadOnlyList<DiscordMemberInfo>> GetMembersAsync(string guildId, CancellationToken cancellationToken)
    {
        const int PageSize = 1000;
        var members = new List<DiscordMemberInfo>();
        string? after = null;
        while (true)
        {
            var page = await GetAsync<List<MemberJson>>($"guilds/{guildId}/members?limit={PageSize}{(after is null ? string.Empty : $"&after={after}")}", cancellationToken);
            members.AddRange(page.Where(m => m.User is { Bot: not true }).Select(m => new DiscordMemberInfo(
                m.User!.Id, m.User.Username, m.Nick ?? m.User.GlobalName ?? m.User.Username, m.JoinedAt, false)));
            if (page.Count < PageSize)
            {
                return members;
            }

            after = page.Where(m => m.User is not null).Max(m => ulong.Parse(m.User!.Id, CultureInfo.InvariantCulture)).ToString(CultureInfo.InvariantCulture);
        }
    }

    public async Task TimeoutMemberAsync(string guildId, string userId, DateTimeOffset? until, CancellationToken cancellationToken)
    {
        var body = new JsonObject { ["communication_disabled_until"] = until is { } u ? Iso(u) : null };
        using var _ = await SendAsync(() => new HttpRequestMessage(HttpMethod.Patch, $"guilds/{guildId}/members/{userId}")
        {
            Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"),
        }, cancellationToken);
    }

    public async Task BanMemberAsync(string guildId, string userId, string? reason, CancellationToken cancellationToken)
    {
        using var _ = await SendAsync(() =>
        {
            var request = new HttpRequestMessage(HttpMethod.Put, $"guilds/{guildId}/bans/{userId}") { Content = new StringContent("{}", Encoding.UTF8, "application/json") };
            if (!string.IsNullOrWhiteSpace(reason))
            {
                request.Headers.Add("X-Audit-Log-Reason", Uri.EscapeDataString(reason));
            }

            return request;
        }, cancellationToken);
    }

    public async Task UnbanMemberAsync(string guildId, string userId, CancellationToken cancellationToken)
    {
        using var _ = await SendAsync(() => new HttpRequestMessage(HttpMethod.Delete, $"guilds/{guildId}/bans/{userId}"), cancellationToken);
    }

    public async Task<DiscordRoleInfo> CreateRoleAsync(string guildId, DiscordRoleChange role, CancellationToken cancellationToken)
    {
        var body = RoleBody(role);
        body["permissions"] = "0";
        using var response = await SendAsync(() => new HttpRequestMessage(HttpMethod.Post, $"guilds/{guildId}/roles") { Content = JsonBody(body) }, cancellationToken);
        return Info(await response.Content.ReadFromJsonAsync<RoleJson>(Json, cancellationToken) ?? throw new DiscordApiException(502, "Discord did not return the role"));
    }

    public async Task<DiscordRoleInfo> EditRoleAsync(string guildId, string roleId, DiscordRoleChange role, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(() => new HttpRequestMessage(HttpMethod.Patch, $"guilds/{guildId}/roles/{roleId}") { Content = JsonBody(RoleBody(role)) }, cancellationToken);
        return Info(await response.Content.ReadFromJsonAsync<RoleJson>(Json, cancellationToken) ?? throw new DiscordApiException(502, "Discord did not return the role"));
    }

    public async Task DeleteRoleAsync(string guildId, string roleId, CancellationToken cancellationToken)
    {
        using var _ = await SendAsync(() => new HttpRequestMessage(HttpMethod.Delete, $"guilds/{guildId}/roles/{roleId}"), cancellationToken);
    }

    public async Task<IReadOnlyList<string>> GetBotRoleIdsAsync(string guildId, CancellationToken cancellationToken)
    {
        var me = await GetAsync<IdJson>("users/@me", cancellationToken);
        var member = await GetAsync<MemberRolesJson>($"guilds/{guildId}/members/{me.Id}", cancellationToken);
        return member.Roles ?? [];
    }

    private static DiscordRoleInfo Info(RoleJson r) => new(r.Id, r.Name, r.Color, r.Position, r.Managed, r.Hoist, r.Mentionable);

    private static JsonObject RoleBody(DiscordRoleChange r) =>
        new() { ["name"] = r.Name, ["color"] = r.Color, ["hoist"] = r.Hoist, ["mentionable"] = r.Mentionable };

    private static StringContent JsonBody(JsonObject body) => new(body.ToJsonString(), Encoding.UTF8, "application/json");

    public async Task AddMemberRoleAsync(string guildId, string userId, string roleId, CancellationToken cancellationToken)
    {
        using var _ = await SendAsync(() => new HttpRequestMessage(HttpMethod.Put, $"guilds/{guildId}/members/{userId}/roles/{roleId}"), cancellationToken);
    }

    public async Task RemoveMemberRoleAsync(string guildId, string userId, string roleId, CancellationToken cancellationToken)
    {
        using var _ = await SendAsync(() => new HttpRequestMessage(HttpMethod.Delete, $"guilds/{guildId}/members/{userId}/roles/{roleId}"), cancellationToken);
    }

    public async Task<string> CreateScheduledEventAsync(string guildId, string name, DateTimeOffset start, DateTimeOffset end, string location, CancellationToken cancellationToken)
    {
        var body = new JsonObject
        {
            ["name"] = name,
            ["scheduled_start_time"] = Iso(start),
            ["scheduled_end_time"] = Iso(end),
            ["privacy_level"] = 2,
            ["entity_type"] = 3,
            ["entity_metadata"] = new JsonObject { ["location"] = location },
        };
        using var response = await SendAsync(() => new HttpRequestMessage(HttpMethod.Post, $"guilds/{guildId}/scheduled-events")
        {
            Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"),
        }, cancellationToken);
        return (await response.Content.ReadFromJsonAsync<IdJson>(Json, cancellationToken))?.Id ?? throw new DiscordApiException(502, "Discord sent an empty answer");
    }

    private static string Iso(DateTimeOffset value) => value.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    public async Task<string> PostMessageAsync(string channelId, DiscordOutgoingMessage message, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(() => new HttpRequestMessage(HttpMethod.Post, $"channels/{channelId}/messages") { Content = MessageContent(message) }, cancellationToken);
        var created = await response.Content.ReadFromJsonAsync<IdJson>(Json, cancellationToken);
        return created?.Id ?? throw new DiscordApiException(502, "Discord did not return the new message");
    }

    public async Task EditMessageAsync(string channelId, string messageId, DiscordOutgoingMessage message, CancellationToken cancellationToken)
    {
        using var _ = await SendAsync(() => new HttpRequestMessage(HttpMethod.Patch, $"channels/{channelId}/messages/{messageId}") { Content = MessageContent(message) }, cancellationToken);
    }

    public async Task DeleteMessageAsync(string channelId, string messageId, CancellationToken cancellationToken)
    {
        using var _ = await SendAsync(() => new HttpRequestMessage(HttpMethod.Delete, $"channels/{channelId}/messages/{messageId}"), cancellationToken);
    }

    public async Task RespondToInteractionAsync(string interactionId, string token, string text, CancellationToken cancellationToken)
    {
        var body = new JsonObject
        {
            ["type"] = 4,
            ["data"] = new JsonObject { ["content"] = text, ["flags"] = 64, ["allowed_mentions"] = new JsonObject { ["parse"] = new JsonArray() } },
        };
        using var _ = await SendAsync(
            () => new HttpRequestMessage(HttpMethod.Post, $"interactions/{interactionId}/{token}/callback") { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") },
            cancellationToken);
    }

    public async Task SendDirectMessageAsync(string userId, string text, CancellationToken cancellationToken)
    {
        string channelId;
        using (var response = await SendAsync(
            () => new HttpRequestMessage(HttpMethod.Post, "users/@me/channels") { Content = new StringContent(new JsonObject { ["recipient_id"] = userId }.ToJsonString(), Encoding.UTF8, "application/json") },
            cancellationToken))
        {
            channelId = (await response.Content.ReadFromJsonAsync<IdJson>(Json, cancellationToken))?.Id ?? throw new DiscordApiException(502, "Discord did not open the DM");
        }

        await PostMessageAsync(channelId, new DiscordOutgoingMessage(text, null, DiscordMention.Parse(DiscordMention.None)), cancellationToken);
    }

    public async Task LeaveGuildAsync(string guildId, CancellationToken cancellationToken)
    {
        using var _ = await SendAsync(() => new HttpRequestMessage(HttpMethod.Delete, $"users/@me/guilds/{guildId}"), cancellationToken);
    }

    public async Task<string> SaveAutoModRuleAsync(string guildId, string? ruleId, DiscordAutoModRule rule, CancellationToken cancellationToken)
    {
        var actions = new JsonArray { new JsonObject { ["type"] = 1 } };
        if (rule.AlertChannelId is not null)
        {
            actions.Add(new JsonObject { ["type"] = 2, ["metadata"] = new JsonObject { ["channel_id"] = rule.AlertChannelId } });
        }

        var metadata = new JsonObject();
        if (rule.Presets.Count > 0)
        {
            metadata["presets"] = new JsonArray([.. rule.Presets.Select(p => (JsonNode)p)]);
        }

        if (rule.RegexPatterns.Count > 0)
        {
            metadata["regex_patterns"] = new JsonArray([.. rule.RegexPatterns.Select(p => (JsonNode)p)]);
        }

        var body = new JsonObject
        {
            ["name"] = rule.Name,
            ["enabled"] = true,
            ["actions"] = actions,
            ["trigger_metadata"] = metadata,
            ["exempt_roles"] = new JsonArray([.. rule.ExemptRoleIds.Select(r => (JsonNode)r)]),
        };
        if (ruleId is null)
        {
            body["event_type"] = 1;
            body["trigger_type"] = rule.TriggerType;
        }

        using var response = await SendAsync(
            () => new HttpRequestMessage(ruleId is null ? HttpMethod.Post : HttpMethod.Patch, $"guilds/{guildId}/auto-moderation/rules{(ruleId is null ? string.Empty : "/" + ruleId)}")
            {
                Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"),
            },
            cancellationToken);
        return (await response.Content.ReadFromJsonAsync<IdJson>(Json, cancellationToken))?.Id ?? ruleId ?? throw new DiscordApiException(502, "Discord did not return the rule");
    }

    public async Task DeleteAutoModRuleAsync(string guildId, string ruleId, CancellationToken cancellationToken)
    {
        try
        {
            using var _ = await SendAsync(() => new HttpRequestMessage(HttpMethod.Delete, $"guilds/{guildId}/auto-moderation/rules/{ruleId}"), cancellationToken);
        }
        catch (DiscordApiException e) when (e.Status == 404)
        {
            // Already removed on Discord.
        }
    }

    public async Task SetSlowModeAsync(string channelId, int seconds, CancellationToken cancellationToken)
    {
        using var _ = await SendAsync(() => Patch($"channels/{channelId}", new { rate_limit_per_user = seconds }), cancellationToken);
    }

    public async Task SetVerificationLevelAsync(string guildId, int level, CancellationToken cancellationToken)
    {
        using var _ = await SendAsync(() => Patch($"guilds/{guildId}", new { verification_level = level }), cancellationToken);
    }

    public async Task PauseInvitesAsync(string guildId, DateTimeOffset until, CancellationToken cancellationToken)
    {
        using var _ = await SendAsync(
            () => new HttpRequestMessage(HttpMethod.Put, $"guilds/{guildId}/incident-actions")
            {
                Content = JsonContent.Create(new { invites_disabled_until = until.UtcDateTime.ToString("O", CultureInfo.InvariantCulture) }),
            },
            cancellationToken);
    }

    public async Task<DiscordUserToken> ExchangeCodeAsync(string code, CancellationToken cancellationToken)
    {
        var o = options.Value;
        using var request = new HttpRequestMessage(HttpMethod.Post, "oauth2/token")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code",
                ["code"] = code,
                ["redirect_uri"] = o.RedirectUri,
            }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{o.ClientId}:{o.ClientSecret}")));
        using var response = await SendRawAsync(request, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        var token = await response.Content.ReadFromJsonAsync<TokenJson>(Json, cancellationToken) ?? throw new DiscordApiException(502, "Discord did not return a token");
        return new DiscordUserToken(token.AccessToken, token.Guild?.Id);
    }

    public async Task<IReadOnlyList<DiscordUserGuild>> GetUserGuildsAsync(string userAccessToken, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "users/@me/guilds");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", userAccessToken);
        using var response = await SendRawAsync(request, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        var guilds = await response.Content.ReadFromJsonAsync<List<UserGuildJson>>(Json, cancellationToken) ?? [];
        return [.. guilds.Select(g => new DiscordUserGuild(
            g.Id, g.Name, g.Icon is null ? null : $"https://cdn.discordapp.com/icons/{g.Id}/{g.Icon}.png", g.Owner,
            long.TryParse(g.Permissions, NumberStyles.Integer, CultureInfo.InvariantCulture, out var p) ? p : 0))];
    }

    public async Task RevokeUserTokenAsync(string userAccessToken, CancellationToken cancellationToken)
    {
        var o = options.Value;
        using var request = new HttpRequestMessage(HttpMethod.Post, "oauth2/token/revoke")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["token"] = userAccessToken, ["token_type_hint"] = "access_token" }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{o.ClientId}:{o.ClientSecret}")));
        try
        {
            using var response = await SendRawAsync(request, cancellationToken);
        }
        catch (DiscordApiException)
        {
            // Best effort: the token expires by itself within a week.
        }
    }

    /// <summary>Snowflakes carry their creation time (ms since 2015-01-01 in the top 42 bits).</summary>
    public static DateTimeOffset CreatedAt(string snowflake) =>
        ulong.TryParse(snowflake, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) ? DiscordEpoch.AddMilliseconds(id >> 22) : DiscordEpoch;

    private static string? ChannelType(int type) => type switch
    {
        0 => DiscordChannelTypes.Text,
        2 => DiscordChannelTypes.Voice,
        4 => DiscordChannelTypes.Category,
        5 => DiscordChannelTypes.Announcement,
        13 => DiscordChannelTypes.Stage,
        _ => null,
    };

    private static HttpContent MessageContent(DiscordOutgoingMessage message)
    {
        var allowed = new JsonObject { ["parse"] = new JsonArray([.. message.Mention.AllowedParse.Select(p => (JsonNode)p)]) };
        if (message.Mention.AllowedRoles.Count > 0)
        {
            allowed["roles"] = new JsonArray([.. message.Mention.AllowedRoles.Select(r => (JsonNode)r)]);
        }

        if (message.Mention.AllowedUsers.Count > 0)
        {
            allowed["users"] = new JsonArray([.. message.Mention.AllowedUsers.Select(u => (JsonNode)u)]);
        }

        var payload = new JsonObject { ["content"] = message.Content, ["allowed_mentions"] = allowed };
        if (message.Buttons is { } buttons)
        {
            payload["components"] = buttons.Count == 0 ? new JsonArray() : new JsonArray(new JsonObject
            {
                ["type"] = 1,
                ["components"] = new JsonArray([.. buttons.Select(b => (JsonNode)new JsonObject { ["type"] = 2, ["style"] = b.Primary ? 1 : 2, ["label"] = b.Label, ["custom_id"] = b.CustomId })]),
            });
        }

        if (message.ReplyToMessageId is { } replyTo)
        {
            payload["message_reference"] = new JsonObject { ["message_id"] = replyTo, ["fail_if_not_exists"] = false };
        }

        if (message.Nonce is { } nonce)
        {
            payload["nonce"] = nonce;
            payload["enforce_nonce"] = true;
        }

        if (message.Embed is { } e)
        {
            var embed = new JsonObject();
            if (e.Title is not null)
            {
                embed["title"] = e.Title;
            }

            if (e.Description is not null)
            {
                embed["description"] = e.Description;
            }

            if (e.Url is not null)
            {
                embed["url"] = e.Url;
            }

            if (e.ImageUrl is not null)
            {
                embed["image"] = new JsonObject { ["url"] = e.ImageUrl };
            }

            if (e.Color is { } color)
            {
                embed["color"] = color;
            }

            payload["embeds"] = new JsonArray(embed);
        }

        var json = payload.ToJsonString();
        if (message.File is null)
        {
            return new StringContent(json, Encoding.UTF8, "application/json");
        }

        var form = new MultipartFormDataContent();
        form.Add(new StringContent(json, Encoding.UTF8, "application/json"), "payload_json");
        var file = new StreamContent(message.File.Open());
        file.Headers.ContentType = new MediaTypeHeaderValue("video/mp4");
        form.Add(file, "\"files[0]\"", message.File.FileName);
        return form;
    }

    private static HttpRequestMessage Patch(string path, object body) => new(HttpMethod.Patch, path) { Content = JsonContent.Create(body) };

    private async Task<T> GetAsync<T>(string path, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(() => new HttpRequestMessage(HttpMethod.Get, path), cancellationToken);
        return await response.Content.ReadFromJsonAsync<T>(Json, cancellationToken) ?? throw new DiscordApiException(502, "Discord sent an empty answer");
    }

    private async Task<HttpResponseMessage> SendAsync(Func<HttpRequestMessage> build, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(options.Value.BotToken))
        {
            throw new DiscordNotConnectedException("Discord is not set up on the server yet. Add the Discord app keys to .env.");
        }

        using var request = build();
        request.Headers.Authorization = new AuthenticationHeaderValue("Bot", options.Value.BotToken);
        var response = await SendRawAsync(request, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken, botCall: true);
        return response;
    }

    private async Task<HttpResponseMessage> SendRawAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        try
        {
            return await http.SendAsync(request, cancellationToken);
        }
        catch (HttpRequestException e)
        {
            throw new DiscordApiException(0, $"Could not reach Discord: {e.Message}");
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new DiscordApiException(0, "Discord did not answer in time");
        }
        catch (Polly.Timeout.TimeoutRejectedException)
        {
            // A transient failure: the outbox tries again, and the nonce keeps a post from appearing twice.
            throw new DiscordApiException(0, "Discord did not answer in time");
        }
    }

    /// <summary>
    /// Turns a failed answer into the hub's errors. For bot calls, 401 and 403 "Missing Access" (50001: the bot is not in
    /// the server) mean TC Bot lost access; other 403s are a missing permission. The body is read once.
    /// </summary>
    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken, bool botCall = false)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        var error = await ReadErrorAsync(response, cancellationToken);
        var status = (int)response.StatusCode;
        var reason = response.ReasonPhrase;
        response.Dispose();
        if (botCall && (status == 401 || (status == 403 && error?.Code == 50001)))
        {
            throw new DiscordNotConnectedException("TC Bot lost access to the server. Reconnect Discord in Settings.");
        }

        if (status == 429)
        {
            throw new DiscordRateLimitedException(TimeSpan.FromSeconds(Math.Max(0.1, error?.RetryAfter ?? 1)));
        }

        if (status == 403)
        {
            throw new DiscordApiException(403, $"TC Bot is missing a permission for this: {error?.Message ?? "Forbidden"}");
        }

        throw new DiscordApiException(status, status >= 500 ? "Discord had a problem. Trying again later." : $"Discord refused the request: {error?.Message ?? reason}");
    }

    private static async Task<ErrorJson?> ReadErrorAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            var text = await response.Content.ReadAsStringAsync(cancellationToken);
            return string.IsNullOrWhiteSpace(text) ? null : JsonSerializer.Deserialize<ErrorJson>(text, Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed record IdJson(string Id);

    private sealed record MemberUserJson(string Id, string Username, string? GlobalName, bool? Bot);

    private sealed record MemberJson(MemberUserJson? User, string? Nick, DateTimeOffset? JoinedAt);

    private sealed record MessageJson(string Id, DateTimeOffset Timestamp);

    private sealed record ErrorJson(string? Message, int? Code, double? RetryAfter);

    private sealed record GuildJson(string Id, string Name, string? Icon, int PremiumTier, int? PremiumSubscriptionCount, int? ApproximateMemberCount, int? ApproximatePresenceCount);

    private sealed record ChannelJson(string Id, int Type, string? Name, string? ParentId, int Position);

    private sealed record RoleJson(string Id, string Name, int Color, int Position, bool Managed, bool Hoist = false, bool Mentionable = false);

    private sealed record MemberRolesJson(IReadOnlyList<string>? Roles);

    private sealed record UserGuildJson(string Id, string Name, string? Icon, bool Owner, string? Permissions);

    private sealed record TokenJson(string AccessToken, GuildRefJson? Guild);

    private sealed record GuildRefJson(string Id);
}
