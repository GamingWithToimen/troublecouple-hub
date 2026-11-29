# Phase 7: Discord, implementation plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:**
- Going live posts the alert in the configured channel with the configured mention.
- Announcements post from the hub.
- The Discord page shows the real server: header stats, channels, recent messages, roles, the TC Bot card with its modules, and the moderation tools.

**Architecture:**
- **REST:** a hand-written `DiscordApi` (`HttpClient`, `Authorization: Bot {token}`) in `TroubleCouple.Integrations.Discord`, behind `IDiscordApi`. It follows the same pattern as `TwitchApi`, so the existing HTTP stub in the integration tests covers it (the stub routes on host + path).
- **Gateway:** Discord.Net `DiscordSocketClient`, behind `IDiscordGateway`. It feeds a singleton `DiscordActivityTracker` (Application layer), which:
  - counts messages per channel per day
  - counts joins and leaves
  - holds the voice counts
  - keeps the last 5 messages in memory (D17)
  - detects raids
  - runs the bot-side caps filter (D11)

  A `DiscordJobs` hosted service flushes the counters every minute and refreshes the guild, channels and roles every 5 minutes.
- **Writes go through the outbox (ADR-003/011):**
  - `discord.message.post`: go-live alert, raid alert, clip feed, clip share, test message, welcome
  - `discord.announcement.post`
  - `discord.schedule.refresh`: the one weekly #stream-schedule message, edited in place
  - `discord.moderation.apply`
  - `discord.leave`

  Saving a setting and queueing its delivery happen in one transaction.
- **Connect flow:** three server redirects:
  1. Discord OAuth `identify guilds`. The user token is kept only in a short-lived, data-protected cookie and is never stored in the database.
  2. Choose a server in the hub. The list holds the guilds where the user has Manage Server.
  3. Bot install with `guild_id` and `disable_guild_select=true`. The callback marks the `discord` integration connected and runs a first refresh.

  It also matches the default channels by name (B6) and the roles (D7c: a managed role whose name contains "Twitch" = "Synced with Twitch").
- **Frontend:**
  - `features/discord/`: page, connect flow, announcement modal, message preview
  - the Overview Discord activity card
  - the clip modal "Share to Discord" button turns on

**Tech Stack:** existing, plus **Discord.Net 3.x** (`Discord.Net.WebSocket`, gateway only), as architecture.md §3 says. REST stays hand-written so it can be tested with the stub.

**Spec:**
- `docs/development-roadmap.md` Phase 7
- `docs/api.md` §9 and `POST /api/clips/{id}/share` (§7)
- `docs/api.md` §11 (integrations connect)
- `docs/database.md` §3.7 and `clips.views_milestone_notified_at` (§3.4)
- `docs/integrations.md` §2 (application, permissions, gateway, feature mapping, testing)
- `docs/design-analysis.md` (`/discord`, announcement form, connect flow, Discord empty states)
- decisions D7c, D11, D13, D17, D31, and B5/B6 (`open-decisions.md` §0)
- prototype `P.discord`, `discordPreview`, `connectFlow('discord')`, `disconnectFlow`, the `announce` modal, the Overview "Discord activity" card, and the `channels` / `roles` / `dmsgs` sample data in `troublecouple-hub-design/app.js`

## Prerequisite from the owner (before the exit check, not before coding)

A Discord application "TC Bot" (Developer Portal):
- **Bot:** create one. Turn on the privileged intents **Server Members** and **Message Content**. Leave Presence off.
- **OAuth2 redirect:** `http://localhost:5173/api/integrations/discord/callback` (and later the production URL).
- **`.env` values** (already listed in `.env.example`): `Discord__ClientId`, `Discord__ClientSecret`, `Discord__BotToken`, `Discord__RedirectUri`.

Without them the API starts normally: the bot service logs "Discord is not configured" and stays idle, and the connect button answers 409 "Discord is not set up on the server yet. Add the Discord app keys to .env.". All tests use the stub and a fake gateway.

## Global Constraints

- **Bot permissions integer:** `1108370254900`, never Administrator. It is the sum of the integrations.md §2.2 list:
  - View Channels 1024
  - Read Message History 65536
  - Send Messages 2048
  - Embed Links 16384
  - Attach Files 32768
  - Mention Everyone 131072
  - Manage Roles 268435456
  - Moderate Members 1099511627776
  - Ban Members 4
  - Manage Channels 16
  - Manage Server 32
  - Manage Events 8589934592
  - Manage Messages 8192

  The install scopes are `bot applications.commands`.
- **Intents:** Guilds, GuildMembers, GuildMessages, MessageContent, GuildVoiceStates, GuildScheduledEvents, AutoModerationExecution. **Never GuildPresences.** "Online now" is `approximate_presence_count` from `GET /guilds/{id}?with_counts=true`, refreshed every 5 minutes.
- **Default channels (B6), matched by name when connecting:**
  - go-live → `live-now`
  - schedule → `stream-schedule`
  - announcements → `announcements`
  - clip feed → `stream-clips`
  - welcome → `new-peeps`
  - test messages, bot log and AutoMod alerts → `mod-log`

  A name that does not exist leaves the setting empty, and the page then asks the team to pick a channel. Role names are read from the server, never hard-coded; the default mention is the role named "Stream Pings" if it exists, else `none`.
- **Template (database.md §5):** the default go-live template is `Hey {role}! {streamer} is live: **{title}** ({game}). Come hang out 💜`.
  - Variables are exactly `{streamer}`, `{title}`, `{game}`, `{role}` and `{link}`. Any other `{word}` is refused with "Unknown variable {word}. Use {streamer}, {title}, {game}, {role} or {link}.".
  - The length is 1–2,000.
  - `{link}` = `https://twitch.tv/{channelLogin}`.
  - `{role}` renders as `<@&id>`, `@everyone`, or an empty string, matching the mention.
- **Mentions:** `role:<id>`, `everyone`, `none`. `allowed_mentions` is always explicit (`parse: []` plus `roles: [id]`, or `parse: ["everyone"]`), so a template can never ping anyone it should not. `everyone` needs `confirmEveryone: true` on announcements; without it the API refuses with "Confirm that you want to notify everyone in the server.".
- **Announcement:** channel, mention and message 1–2,000 ("Write a message first" when empty). It takes an `Idempotency-Key` header (a repeat with the same key returns the first result) and a rate limit of 10 per minute (429 with `Retry-After`).
- **Privacy (D17):** no Discord message text is stored in the database. Only the last 5 messages are held in memory for "Recent messages"; after a restart the list is empty until new messages arrive. Counts are stored per day.
- **D11 caps filter:** the bot deletes a message when it has at least 10 letters and more than 70 % of those letters are capitals. Mods, VIPs, bots and the team's roles are exempt. Every deletion is a `discord.caps_deleted` audit row; no text is stored.
- **Raid protection:** more than 30 joins within 60 seconds → `PUT /guilds/{id}/incident-actions` with `invites_disabled_until` = now + 10 minutes (the prototype's "Lock new joins for 10 minutes"), an audit row, and a post in #mod-log.
- **Slow mode:** `rate_limit_per_user = 10` on the channel named `general`.
- **Verification level:** Low = 1, Medium = 2, High = 3.
- **D13:**
  - The welcome message is an editable template with the variable `{member}`. Its default is `Welcome {member} to the Clubhouse! Say hi in #general 💜`.
  - "Birthday shout-outs" stays off and disabled ("Coming later").
  - "View logs" lists the bot's recent `audit_log` rows whose `action` starts with `discord.`.
  - "New role" opens Discord's role settings (`https://discord.com/channels/{guildId}`) in a new tab.
  - No slash commands.
- **D7c:** the "Subscriber role sync" module only controls whether the hub shows the "Synced with Twitch" badge. The hub never assigns subscriber roles.
- **Go-live alert:** sent once per broadcast (outbox dedupe key `discord.golive:{streamId}`). It is sent only when all three hold:
  - notification `on_go_live` is on
  - module `go_live_alerts` is on
  - the matched planned stream has `post_discord_alert = true`; an unplanned stream counts as true

  The embed carries the title, the game, the Twitch thumbnail (`{width}x{height}` → `1280x720`) and the link.
- **Clip feed:** module `clip_feed` posts each clip once when the team sets it to **Published**. Twitch processing clips are not posted until a person reviews them, so the #stream-clips feed never shows clips the team did not want. `on_clip_views` posts once when a clip first passes 1,000 views (`views_milestone_notified_at`). Share (`POST /api/clips/{id}/share`) posts a clip on demand, also for drafts.
- **Upload share (D31):** the mp4 is attached when it fits Discord's limit for the server's boost tier (tiers 0–1: 10 MB, tier 2: 50 MB, tier 3: 100 MB). Otherwise the API answers 409 "This file is larger than Discord allows for the server ({size}). Share a shorter clip.".
- **Copy:** every visible sentence is taken from the prototype where it exists. New sentences are written in the same tone.
- **Visual comparison:** the Discord page joins the Playwright comparison with a fixture built from the prototype sample data. New elements carry `data-added`.
- **New dependencies:** `Discord.Net.WebSocket` 3.x only.

## Review Focus

1. **The bot is not in the server any more (kicked) or the token is revoked.** Expected:
   - Discord answers 401/403 → the integration goes to `error` with "TC Bot lost access to the server. Reconnect Discord in Settings.".
   - The sidebar pill turns amber and outbox posts fail visibly; nothing crashes the host.
   - *Test in Task 2:* `Unauthorized_marks_the_integration_as_error`.
2. **Discord rate limits a post (429 with `retry_after`).** Expected: the outbox retries after the given time and the message is posted once, never twice. *Test in Task 2:* `A_rate_limited_post_is_retried_not_duplicated`.
3. **A channel or role chosen in the settings was deleted on Discord.** Expected:
   - The next refresh drops it from the lists, and the settings show "Pick a channel" instead of a dead id.
   - A go-live alert with no channel is skipped with an audit row, not retried forever.
   - *Test in Task 6:* `A_deleted_channel_skips_the_alert_and_says_why`.
4. **A template with a pasted unknown variable or a raw `@everyone` text.** Expected:
   - An unknown variable is refused by name.
   - Literal `@everyone` text does not ping, because `allowed_mentions` decides.
   - *Tests in Task 1:* `Unknown_variables_are_named`; in Task 6: `Typed_everyone_in_a_template_does_not_ping`.
5. **Go-live reported twice (EventSub reconnect plus the reconcile poll).** Expected: one alert. *Test in Task 6:* `Going_live_twice_posts_one_alert`.

---

### Task 1: Schema, domain and template rendering

**Files:**
- Create in `server/src/TroubleCouple.Domain/Discord/`: `DiscordGuild.cs`, `DiscordChannel.cs`, `DiscordRole.cs`, `DiscordSettings.cs` (notification settings, bot modules and moderation settings as three 1-row entities), `DiscordAnnouncement.cs`, `DiscordDailyStats.cs`, `DiscordTemplate.cs`
- Create: `server/src/TroubleCouple.Infrastructure/Persistence/Configurations/Discord*.cs`, and migration `Discord`, which seeds the three settings rows with the defaults
- Modify: `Clip.cs` (`ViewsMilestoneNotifiedAt`, `DiscordPostedAt`), `IAppDbContext`, `AppDbContext`
- Test: `server/tests/TroubleCouple.Domain.Tests/Discord/DiscordTemplateTests.cs`, `DiscordSettingsTests.cs`

**Interfaces:**
- Produces:
  - Tables per database.md §3.7. Additions:
    - `discord_notification_settings` gets `go_live_channel_id`, `schedule_channel_id`, `clip_channel_id`, `welcome_channel_id`, `log_channel_id` (replacing the single `channel_id`), `welcome_template` and `schedule_message_id`
    - `discord_channels.messages_today` is not stored; it is read from `discord_channel_daily_stats`
  - `DiscordTemplate.Variables = ["streamer","title","game","role","link"]`
  - `IReadOnlyList<string> DiscordTemplate.Validate(string template, IReadOnlyList<string> variables)` returns the error sentences (empty = valid): "Write a message first", "Keep it under 2,000 characters", and "Unknown variable {x}. Use …".
  - `string DiscordTemplate.Render(string template, IReadOnlyDictionary<string,string> values)`: unknown keys stay literally.
  - `record DiscordMention(string Kind, string? RoleId)` with:
    - `static DiscordMention Parse(string value)`, which throws `DomainValidationException("mention", "Choose a role, @everyone or no mention")`
    - `string Text`
    - `AllowedMentions` (`Parse`, `Roles`)
  - `DiscordNotificationSettings.Update(...)` validates the template through `DiscordTemplate.Validate` (field `template`) and the welcome template (field `welcomeTemplate`, variable `member`).
  - `DiscordBotModules` with five bools. `birthday_shoutouts` cannot be set to true: it throws "Birthday shout-outs are coming later".
  - `DiscordModerationSettings`: five bools, `VerificationLevel` 1–3, `AutomodRuleIds` (jsonb dictionary).
  - `DiscordAnnouncement.Create(channelId, mention, message, userId, now)`: status `pending`; `MarkPosted(messageId, now)`; `MarkFailed(error)`.

- [ ] **Step 1:** Write the failing tests:
  - `Default_template_is_valid_and_renders_the_prototype_preview`: render with TroubleCouple / "It Takes Two finale" / "It Takes Two" / `@Stream Pings` → "Hey @Stream Pings! TroubleCouple is live: **It Takes Two finale** (It Takes Two). Come hang out 💜"
  - `Unknown_variables_are_named` (`{viewers}` → "Unknown variable {viewers}. Use {streamer}, {title}, {game}, {role} or {link}.")
  - `Empty_and_too_long_templates_are_refused`
  - `Mentions_parse_and_limit_who_is_pinged` (`role:123` → allowed roles `[123]`, parse empty; `everyone` → parse `["everyone"]`; `none` → nothing)
  - `Birthday_shout_outs_cannot_be_turned_on`
  - `An_announcement_starts_pending_and_records_the_message_id`
- [ ] **Step 2:** Run `dotnet test server/tests/TroubleCouple.Domain.Tests --filter Discord`. Expected: FAIL (types missing).
- [ ] **Step 3:** Implement the entities, the configurations and the migration (README command, with dummy env vars as before). The seed data follows Global Constraints.
- [ ] **Step 4:** Run the domain tests, then the integration suite (applies the migration). Expected: PASS.
- [ ] **Step 5:** Commit `feat(domain): Discord server, settings, announcements and the go-live template`.

### Task 2: Discord REST client

**Files:**
- Create: `server/src/TroubleCouple.Application/Abstractions/IDiscordApi.cs`
- Create: `server/src/TroubleCouple.Integrations.Discord/DiscordApi.cs`, `DiscordOptions.cs`, `DependencyInjection.cs`
- Modify: `server/src/TroubleCouple.Api/Program.cs` (register), `server/tests/TroubleCouple.Api.IntegrationTests/HubFactory.cs`. The Discord `HttpClient` uses the same stub handler as Twitch, with `Discord:BotToken=test-bot`, `ClientId=1111`, `ClientSecret=s`, `RedirectUri=http://localhost/api/integrations/discord/callback`.
- Test: `server/tests/TroubleCouple.Integrations.Tests/Discord/DiscordApiTests.cs`, `server/tests/TroubleCouple.Api.IntegrationTests/Discord/DiscordErrorTests.cs`

**Interfaces:**
- Produces (base `https://discord.com/api/v10`):
  - `DiscordOptions { ClientId, ClientSecret, BotToken, RedirectUri, bool IsConfigured }`
  - Records:
    - `DiscordGuildInfo(Id, Name, IconUrl, PremiumTier, PremiumSubscriptionCount, MemberCount, PresenceCount, CreatedAt)`
    - `DiscordChannelInfo(Id, Name, Type, ParentId, Position)`
    - `DiscordRoleInfo(Id, Name, Color, Position, Managed)`
    - `DiscordUserGuild(Id, Name, IconUrl, bool Owner, long Permissions)`
    - `DiscordUserToken(AccessToken, string? GuildId)`
    - `DiscordEmbed(Title, Description, Url, ImageUrl, Color)`
    - `DiscordOutgoingMessage(string Content, DiscordEmbed? Embed, DiscordMention Mention, DiscordAttachment? File)`
  - Bot-token calls:
    - `GetGuildAsync(guildId)` (`?with_counts=true`)
    - `GetChannelsAsync`, `GetRolesAsync`
    - `GetRoleMemberCountsAsync(guildId)`: `GET /guilds/{id}/roles/member-counts`; if it answers 404, counts come from the gateway member cache
    - `PostMessageAsync(channelId, msg) → messageId`
    - `EditMessageAsync`, `DeleteMessageAsync`
    - `LeaveGuildAsync`
    - `CreateOrUpdateAutoModRuleAsync(guildId, ruleId?, rule) → ruleId`, `DeleteAutoModRuleAsync`
    - `SetSlowModeAsync(channelId, seconds)`
    - `SetVerificationLevelAsync(guildId, level)`
    - `PauseInvitesAsync(guildId, until)`
  - User-token calls (OAuth):
    - `ExchangeCodeAsync(code) → DiscordUserToken` (`POST /oauth2/token`; for the bot install the response includes `guild`)
    - `GetUserGuildsAsync(userToken)`
  - Errors:
    - `DiscordNotConnectedException` (401/403, or no bot token)
    - `DiscordRateLimitedException(TimeSpan retryAfter)` on 429
    - `DiscordApiException(int status, string message)`
  - The outbox processor reschedules a `DiscordRateLimitedException` at `retryAfter` without counting an attempt (extend `OutboxProcessor` with this one case).

- [ ] **Step 1:** Write the failing tests:
  - `Bot_calls_send_the_bot_token` (`Authorization: Bot test-bot`)
  - `Guild_is_read_with_counts`
  - `Posting_sends_explicit_allowed_mentions` (role mention → body contains `"allowed_mentions":{"parse":[],"roles":["123"]}`)
  - `Files_are_sent_as_multipart` (`payload_json` part plus `files[0]`)
  - `A_rate_limited_post_is_retried_not_duplicated` (integration test: 429 `{"retry_after":1.5}`, then 200 → one message id, two calls, the outbox attempt count unchanged)
  - `Unauthorized_marks_the_integration_as_error` (integration: 401 on a post → `integrations.discord.state = error`, message "TC Bot lost access to the server. Reconnect Discord in Settings.")
- [ ] **Step 2:** Run the tests. Expected: FAIL.
- [ ] **Step 3:** Implement `DiscordApi` with `System.Net.Http.Json` and snake_case options, the same way `TwitchApi` is built.
- [ ] **Step 4:** Run the tests. Expected: PASS.
- [ ] **Step 5:** Commit `feat(discord): REST client for guild data, messages, AutoMod and OAuth`.

### Task 3: Connect and disconnect

**Files:**
- Create: `server/src/TroubleCouple.Application/Discord/DiscordConnectService.cs`, `DiscordRefreshService.cs`
- Create: `server/src/TroubleCouple.Api/Controllers/DiscordIntegrationController.cs` (route `api/integrations/discord`)
- Modify: `IntegrationsService` (Discord row: account name = guild name, permission count = 13)
- Test: `server/tests/TroubleCouple.Api.IntegrationTests/Discord/DiscordConnectTests.cs`

**Interfaces:**
- Consumes: Task 2 client; `Integration.Connect/Disconnect/MarkError`.
- Produces:
  - `GET connect` → 302 to `https://discord.com/oauth2/authorize?client_id=&response_type=code&scope=identify%20guilds&redirect_uri=&state=` (state in a data-protected cookie `tc_discord_oauth`, 10 minutes).
  - `GET callback?code=&state=`:
    - Step 1 (no `guild_id`): keeps the user token in the protected cookie and redirects to `/settings/integrations?discord=choose`.
    - Step 3 (`guild_id` present): `ExchangeCodeAsync`; the guild must equal the chosen one; then `Connect`, `DiscordRefreshService.RefreshAsync`, `ApplyDefaultsAsync`, audit `integration.connected`, and redirect to `/settings/integrations?discord=connected`.
    - A wrong state or a denied consent redirects to `?discord=failed&reason=…`.
  - `GET guilds` → `[{ id, name, iconUrl, memberCount?, role: "Owner"|"Admin" }]`. Only guilds with the owner flag or permission bit `0x20` are listed, ordered with the owned ones first.
  - `GET install?guildId=` → 302 to the bot authorize URL with `permissions=1108370254900&scope=bot%20applications.commands&guild_id=&disable_guild_select=true&response_type=code&redirect_uri=&state=`. The guild must be in the user's list (403 otherwise).
  - `DELETE ?leaveServer=true|false` → disconnect; `leaveServer` queues `discord.leave`.
  - `POST sync` → refresh now.
  - `DiscordRefreshService.RefreshAsync(ct)`:
    - upserts `discord_guild`, `discord_channels` and `discord_roles`; removes the channels and roles that are gone
    - a managed role whose name contains "Twitch" → `synced_with_twitch`
    - clears setting ids that point at removed channels or roles
  - `ApplyDefaultsAsync` matches the B6 channel names and the "Stream Pings" role (Global Constraints).

- [ ] **Step 1:** Write the failing tests:
  - `Connect_redirects_to_discord_with_identify_and_guilds`
  - `Only_servers_with_manage_server_are_offered` (3 guilds: owner, `permissions=32`, `permissions=1024` → 2 listed)
  - `Installing_the_bot_connects_the_server_and_applies_the_default_channels` (channels `live-now`, `mod-log`, `general`, roles "Stream Pings" and managed "Twitch Subscriber" → go-live channel = live-now, mention = role, Twitch Subscriber synced)
  - `A_wrong_state_is_refused`
  - `Disconnect_can_remove_the_bot_from_the_server` (outbox `discord.leave` queued only when `leaveServer=true`)
  - `Without_app_keys_connect_explains_the_setup` (409 sentence from the Prerequisite)
- [ ] **Step 2:** Run. Expected: FAIL.
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** Run. Expected: PASS.
- [ ] **Step 5:** Commit `feat(discord): connect flow with server choice and bot install, disconnect, refresh`.

### Task 4: Bot service, activity tracking and jobs

**Files:**
- Create: `server/src/TroubleCouple.Application/Abstractions/IDiscordGateway.cs`, `server/src/TroubleCouple.Application/Discord/DiscordActivityTracker.cs`, `DiscordEventHandler.cs`
- Create: `server/src/TroubleCouple.Integrations.Discord/DiscordGateway.cs` (Discord.Net) and `DiscordBotService.cs` (hosted service)
- Create: `server/src/TroubleCouple.Infrastructure/Jobs/DiscordJobs.cs`
- Test: `server/tests/TroubleCouple.Application.Tests/Discord/DiscordActivityTrackerTests.cs`, `server/tests/TroubleCouple.Api.IntegrationTests/Discord/DiscordBotTests.cs` (with a `FakeDiscordGateway` registered by `HubFactory`)

**Interfaces:**
- Produces:
  - `IDiscordGateway`:
    - `Task StartAsync(ct)`, `Task RestartAsync(ct)`
    - `DiscordBotStatus Status { State ("online"|"connecting"|"offline"), Username, Version, ConnectedSince, LatencyMs }`
    - `Task DeleteMessageAsync(channelId, messageId)`
    - `event Func<DiscordGatewayEvent, Task> Received`
  - `DiscordGatewayEvent` subtypes:
    - `MessageSeen(ChannelId, MessageId, AuthorName, bool IsBot, IReadOnlyList<string> AuthorRoleIds, string? Content, DateTimeOffset At)`
    - `MemberJoined(UserId, Name, At)`, `MemberLeft(UserId, At)`
    - `VoiceCountChanged(ChannelId, Count)`
    - `AutoModBlocked(At)`
  - `DiscordActivityTracker` (singleton):
    - `void Record(DiscordGatewayEvent e)`
    - `IReadOnlyList<RecentMessage> Recent` (last 5, newest first; attachments only → "posted an image" as in the prototype)
    - `DiscordCounters TakeCounters()` (messages per channel, joins, leaves, AutoMod blocks since the last take)
    - `IReadOnlyDictionary<string,int> VoiceCounts`
    - `bool IsRaid(DateTimeOffset now)` (> 30 joins in the last 60 s)
  - `DiscordEventHandler.HandleAsync(e)`:
    - caps filter (D11 rule, exempt roles = Moderators, VIP, Streamers and the bot's own) → `DeleteMessageAsync` and audit `discord.caps_deleted`
    - raid → `PauseInvitesAsync` once per 10 minutes, audit `discord.raid_locked`, and a #mod-log post
    - welcome → outbox post when the module is on and a welcome channel is set
  - `DiscordJobs`:
    - every minute: flush the counters into `discord_daily_stats` / `discord_channel_daily_stats` for the workspace's local date
    - every 5 minutes: `RefreshAsync` (presence count)
    - daily: `member_count` snapshot (feeds Analytics growth `discordMembers`)
  - `DiscordBotService` idles with the log line "Discord is not configured" when `IsConfigured` is false or the integration is not connected. It starts and stops when the integration connects and disconnects.

- [ ] **Step 1:** Write the failing tests:
  - `Recent_messages_keep_the_last_five_without_storing_text` (7 messages → 5 in memory; no table gets a text column, checked through `information_schema`)
  - `Messages_are_counted_per_channel_and_day` (flush at 23:59 and 00:01 workspace time → two dates)
  - `Caps_filter_deletes_shouting_but_spares_mods_and_short_messages` ("WHO TURNED OFF THE LIGHTS" deleted; "OK LOL" kept; mod kept)
  - `More_than_30_joins_in_a_minute_pause_invites_once`
  - `Welcome_posts_only_when_the_module_is_on`
  - `Bot_idles_when_discord_is_not_configured`
- [ ] **Step 2:** Run. Expected: FAIL.
- [ ] **Step 3:** Implement. `DiscordGateway` maps Discord.Net events to `DiscordGatewayEvent`. It is excluded from the tests; the tests replace it with `FakeDiscordGateway`.
- [ ] **Step 4:** Run. Expected: PASS.
- [ ] **Step 5:** Commit `feat(discord): TC Bot gateway service, activity counters, caps filter, raid lock, welcome`.

### Task 5: Discord read API and bot controls

**Files:**
- Create: `server/src/TroubleCouple.Application/Discord/DiscordService.cs`, `server/src/TroubleCouple.Api/Controllers/DiscordController.cs` (route `api/discord`, policy `discord.read`; writes use `discord.write`)
- Test: `server/tests/TroubleCouple.Api.IntegrationTests/Discord/DiscordEndpointsTests.cs`

**Interfaces:**
- Produces (api.md §9; all answer 409 "Discord is not connected. Connect it in Settings." when disconnected):
  - `GET server` → `{ name, iconUrl, guildId, boostTier, boostCount, createdAt, members, online, joinedThisWeek, leftThisWeek }`
  - `GET activity?days=14` → `{ days: [{ date, messages }], online, messagesToday }`. Days without data are 0; `days` is 7–30.
  - `GET channels` → `[{ category, voice, channels: [{ id, name, messagesToday, share, inVoice }] }]`. `share` = the channel's messages today ÷ the busiest channel's, as 0–100; the order follows Discord's positions.
  - `GET messages/recent` → `[{ author, bot, channel, text, at }]`
  - `GET roles` → `[{ id, name, color, members, managed, syncedWithTwitch }]`. `syncedWithTwitch` is shown only while the `subscriber_role_sync` module is on (D7c).
  - `GET bot` → `{ state, username, version, upSince, latencyMs, modules: { goLiveAlerts, clipFeed, welcomeMessages, subscriberRoleSync, birthdayShoutouts } }`
  - `PATCH bot/modules` (partial) → bot DTO, audit `discord.module_changed`
  - `POST bot/restart` → 202, audit `discord.bot_restarted`
  - `GET bot/logs?limit=20` (max 100) → `[{ action, details, at }]`

- [ ] **Step 1:** Write the failing tests:
  - `Server_header_counts_this_weeks_joins_and_leaves`
  - `Activity_fills_missing_days_with_zero`
  - `Channel_share_is_relative_to_the_busiest_channel` (general 1932 → 100, clips 241 → 12)
  - `Synced_badge_follows_the_subscriber_role_module`
  - `Turning_on_birthday_shout_outs_is_refused`
  - `Everything_explains_when_discord_is_not_connected`
- [ ] **Step 2:** Run. Expected: FAIL.
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** Run. Expected: PASS.
- [ ] **Step 5:** Commit `feat(discord): server, activity, channels, recent messages, roles and bot endpoints`.

### Task 6: Stream notifications, go-live, raid, schedule post and clip feed

**Files:**
- Create: `server/src/TroubleCouple.Application/Discord/DiscordNotificationService.cs`, `DiscordPostHandler.cs` (`discord.message.post`), `DiscordScheduleHandler.cs` (`discord.schedule.refresh`)
- Modify:
  - `LiveStreamService.OnlineAsync` (queue the go-live alert)
  - `TwitchEventSubService` (subscribe `channel.raid` with `from_broadcaster_user_id`, handled by `OnRaidAsync(toLogin, viewers)`)
  - `StreamService` (create, edit, publish, cancel and delete queue `discord.schedule.refresh`, deduped while one is pending)
  - `ClipService.SetStatusAsync` (on Published) and `ClipSyncService.RefreshViewsAsync` (1,000-view milestone)
  - `ClipsController` (`POST {id}/share`)
- Test: `server/tests/TroubleCouple.Api.IntegrationTests/Discord/DiscordNotificationTests.cs`

**Interfaces:**
- Produces:
  - `GET /api/discord/notifications` → `{ onGoLive, onScheduleChange, onClipViews, onRaid, goLiveChannelId, mention, template, welcomeTemplate, channels: [{id,name}], roles: [{id,name}] }`
  - `PUT /api/discord/notifications` → validates (400 with `errors.template` etc.) and saves.
  - `POST /api/discord/notifications/test` (body `{ template? }`, so the unsaved text can be tested) → posts the rendered template with sample values (the next scheduled stream, or "Test stream" / "Just Chatting") in the log channel. The answer is 202 `{ channel: "#mod-log" }`, and the web toast reads "Test message sent | Check #mod-log in your Discord server.".
  - Go-live:
    - `DiscordNotificationService.QueueGoLiveAsync(Broadcast stream, ct)` follows the Global Constraints rules and dedupe key.
    - No channel → audit `discord.alert_skipped` with "No go-live channel is set" and no outbox row.
  - Raid: an embed "We're raiding {toLogin} with {viewers} viewers 💜", sent only when `onRaid` is on.
  - Schedule post: one message lists the next 7 days of scheduled streams in the workspace timezone ("**Fri 27 Nov** · 20:00 · It Takes Two finale (It Takes Two)"). The message id is stored in `schedule_message_id`; a 404 on edit posts a new message. Drafts never appear.
  - Clip feed / share: an embed with the clip title, the "Clipped by {creator}" description, the thumbnail and the URL. For uploads it attaches the file (Global Constraints limit). `clips.discord_posted_at` prevents a second automatic post; Share always posts.

- [ ] **Step 1:** Write the failing tests:
  - `Going_live_posts_the_template_in_the_go_live_channel_with_the_mention`. Exit criterion: the rendered text, the embed, `allowed_mentions.roles = [streamPingsId]`, channel live-now.
  - `Going_live_twice_posts_one_alert`
  - `A_stream_planned_without_the_alert_posts_nothing`
  - `A_deleted_channel_skips_the_alert_and_says_why`
  - `Typed_everyone_in_a_template_does_not_ping` (template "@everyone {title}" with mention none → `allowed_mentions.parse` empty)
  - `Unknown_template_variables_are_refused_on_save`
  - `Send_test_posts_the_unsaved_template_in_mod_log`
  - `Raid_alert_posts_only_when_enabled`
  - `Schedule_changes_edit_the_one_schedule_message` (two edits → one POST, then PATCH)
  - `Publishing_a_clip_posts_it_once_to_the_clip_feed`
  - `A_clip_passing_1000_views_is_announced_once`
  - `Sharing_an_upload_attaches_the_file_or_explains_the_limit`
- [ ] **Step 2:** Run. Expected: FAIL.
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** Run. Expected: PASS.
- [ ] **Step 5:** Commit `feat(discord): go-live, raid, schedule post, clip feed and share through the outbox`.

### Task 7: Announcements and moderation settings

**Files:**
- Create: `server/src/TroubleCouple.Application/Discord/DiscordAnnouncementService.cs`, `DiscordAnnouncementHandler.cs`, `DiscordModerationService.cs`, `DiscordModerationHandler.cs`
- Create: `server/src/TroubleCouple.Api/Middleware/IdempotencyFilter.cs`; rate limiter policy `discord-post` (10/min) in `Program.cs`
- Test: `server/tests/TroubleCouple.Api.IntegrationTests/Discord/AnnouncementTests.cs`, `ModerationSettingsTests.cs`

**Interfaces:**
- Produces:
  - `POST /api/discord/announcements` `{ channelId, mention, message, confirmEveryone? }` → 202 `{ id, status: "pending", channel }`. It stores a `discord_announcements` row and queues `discord.announcement.post`. The handler marks the row posted or failed; on failure it raises an in-app notification "Announcement could not be posted".
  - The idempotency filter keeps `(key, user, path) → response` in a new `idempotency_keys` table (created by this task's migration `DiscordAnnouncements`; added to database.md §3.8 in Task 10) for 24 h.
  - `GET /api/discord/moderation` → `{ automodFilter, blockUnknownLinks, capsFilter, raidProtection, slowModeGeneral, verificationLevel: "low"|"medium"|"high" }`
  - `PUT /api/discord/moderation` saves and queues one `discord.moderation.apply`. The handler:
    - AutoMod filter: a keyword-preset rule (presets 1, 2, 3) with the actions block + alert to the log channel
    - links: a keyword rule with regex `https?://`, exempt roles Moderators, VIP and the synced subscriber role
    - creates, updates or deletes the rules by the stored ids
    - slow mode on `general` 10 s or 0
    - the verification level

    The caps filter and raid protection are applied bot-side (Task 4) and need no Discord call.

- [ ] **Step 1:** Write the failing tests:
  - `An_announcement_is_posted_through_the_outbox`
  - `Everyone_needs_confirmation`
  - `An_empty_message_is_refused` ("Write a message first")
  - `The_same_idempotency_key_posts_once`
  - `More_than_ten_posts_a_minute_are_rate_limited` (11th → 429 with `Retry-After`)
  - `A_failed_announcement_is_marked_and_notified`
  - `Turning_on_the_automod_filter_creates_one_rule_and_updates_it_later` (second save → PATCH on the stored id, not a new rule)
  - `Slow_mode_and_verification_level_are_applied`
- [ ] **Step 2:** Run. Expected: FAIL.
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** Run. Expected: PASS.
- [ ] **Step 5:** Commit `feat(discord): announcements with idempotency and rate limit; moderation tools applied to the server (D11)`.

### Task 8: Discord page

**Files:**
- Create in `web/src/features/discord/`:
  - `api.ts`
  - `DiscordPage.tsx`, `ServerHeader.tsx`
  - `NotificationSettings.tsx`, `DiscordMessagePreview.tsx`
  - `BotCard.tsx`, `ChannelsCard.tsx`, `RecentMessages.tsx`, `RolesCard.tsx`
  - `ModerationTools.tsx`, `template.ts`
- Modify: `web/src/app/router.tsx` (`/discord`)
- Test: `web/src/features/discord/DiscordPage.test.tsx`, `template.test.ts`

**Interfaces:**
- Consumes: Tasks 5–7 endpoints.
- Produces:
  - `renderPreview(template, values)` (same rules as the server).
  - `insertAtCaret(textarea, text)`.
  - Layout:
    - prototype `P.discord`: card order, the "srv" header with four stats and "Open in Discord" (`https://discord.com/channels/{guildId}`)
    - the "Stream notifications" card: four switches, Channel and Mention selects, the Message textarea with variable chips, a live preview "Preview in #{channel}", and Send test
    - the TC Bot card: an Online/Connecting/Offline badge, "{username} · v{version} · up {n} days · {ms} ms latency", the five module switches (Birthday disabled with the title "Coming later"), "Restart bot", and "View logs" (a modal with the log rows)
    - the Channels / Recent messages / Roles cards; "New role" opens Discord in a new tab (D13)
    - "Moderation tools" with the five switches and Verification level
  - Not connected → the prototype empty state "Connect your Discord server". Its button starts the connect flow.
  - Settings save on change: the switches and selects at once, the template after 600 ms of no typing. Template errors show under the field.

- [ ] **Step 1:** Write the failing tests:
  - `shows the connect prompt when Discord is not connected`
  - `the preview updates on every keystroke and inserts variables at the caret`
  - `an unknown variable is shown under the message`
  - `send test reports the channel`
  - `birthday shout-outs is disabled and says coming later`
  - `moderation switches save at once`
  - `recent messages are empty after a restart with a note` ("New messages appear here while TC Bot is online.")
- [ ] **Step 2:** Run `npx vitest run src/features/discord`. Expected: FAIL.
- [ ] **Step 3:** Implement with the prototype's classes (`srv`, `srvstats`, `dmsg`, `botcard`, `chan`, `ccat`, `role`, `msg`, `setrow`).
- [ ] **Step 4:** Run. Expected: PASS. `tsc` and lint are clean.
- [ ] **Step 5:** Commit `feat(web): Discord page with notifications, live preview, TC Bot, channels, messages, roles and moderation`.

### Task 9: Connect flow, announcement modal, Overview card, clip share

**Files:**
- Create: `web/src/features/discord/ConnectDiscordFlow.tsx`, `DisconnectDiscord.tsx`, `AnnouncementModal.tsx`, `DiscordActivityCard.tsx`
- Modify: the `SettingsPage` integrations tab (wiring, and `?discord=choose|connected|failed` opens the matching step), `OverviewPage` (Discord activity card, the "Announce on Discord" quick action opens the modal), the Create menu (`TopBar`), and `ClipModal` (Share to Discord turns on when connected)
- Test: `web/src/features/discord/ConnectDiscordFlow.test.tsx`, `AnnouncementModal.test.tsx`, plus additions to the Overview and Clips tests

**Interfaces:**
- Produces:
  - The connect flow matches the prototype `connectFlow('discord')`:
    - step 0: the permission list and "Authorize on Discord" (navigates to `/api/integrations/discord/connect`)
    - step 1 "Choose a server": radio options with "{members} members · you are {role}", Back, and "Add TC Bot" (navigates to `install?guildId=`)
    - the "Waiting for Discord…" step while away
    - success: "TC Bot joined {server}. Go-live alerts will post in #{channel}."
    - failure: "Could not connect Discord" with the reason and Try again
  - Disconnect matches the prototype `disconnectFlow`, plus a checkbox "Also remove TC Bot from the server" (`data-added`).
  - The announcement modal matches the prototype `announce`:
    - Channel / Mention / Message, with "Write a message first"
    - @everyone shows a confirm line "This notifies all {members} members." with an explicit checkbox
    - the button is "Post now", and the toast is "Announcement posted | TC Bot posted in #{channel}."
    - it sends an `Idempotency-Key` (`crypto.randomUUID()` per open modal)
  - The Overview Discord activity card: "Online now", "Messages today", a 14-day bar chart (`#5865f2`, aria-label "Bar chart of Discord messages per day, last 14 days"), and the top 3 Community channels. When not connected it shows the existing empty state.
  - Clip share: the toast "Shared to Discord | TC Bot posted it in #{channel}."; a 409 shows its sentence.

- [ ] **Step 1:** Write the failing tests:
  - `choosing a server installs the bot for that server`
  - `a failed connect explains why and offers try again`
  - `disconnect can also remove the bot`
  - `announcement needs a message and confirms everyone`
  - `the same modal sends the same idempotency key on a double click`
  - `overview shows discord activity when connected`
  - `share to discord posts the clip`
- [ ] **Step 2:** Run. Expected: FAIL.
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** Run the full web suite. Expected: PASS.
- [ ] **Step 5:** Commit `feat(web): Discord connect flow, announcements, Overview activity card and clip sharing`.

### Task 10: Visual comparison, docs, exit

**Files:**
- Create: `web/e2e/discord-fixture.ts` (the prototype `channels`, `roles`, `dmsgs`, the server header, and the 14-day `dd` series)
- Modify: `web/e2e/visual.spec.ts` (Discord page at 1440 / 900 / 390; hide `[data-added]` and the relative times)
- Modify docs:
  - `api.md` §9: actual DTOs, share, test body
  - `database.md` §3.7: the changed columns, `idempotency_keys`
  - `integrations.md` §2: what was built, the role-count fallback
  - `open-decisions.md`: record the clip feed rule "post on Published" and the upload share limit as D32
  - `README.md`: "Discord" setup with the Developer Portal steps from the Prerequisite
  - `development-roadmap.md`: Phase 7 done
  - `adr/013-discord-bot.md`: Discord.Net only for the gateway, hand-written REST, in-memory recent messages
- [ ] **Step 1:** Run `npx playwright test`. Expected: the new Discord comparisons FAIL until the fixture and page match; fix until they PASS at the 2 % tolerance.
- [ ] **Step 2:** Run the whole verification: `dotnet format --verify-no-changes`, `dotnet test`, `npx vitest run`, `npx tsc -b`, `npm run lint`, `npx playwright test`. Expected: all PASS.
- [ ] **Step 3:** Commit `docs: Discord phase (ADR-013, D32, setup in the README); visual comparison for the Discord page`.
- [ ] **Step 4 (owner):** The exit check with the real app:
  1. Fill in `.env`.
  2. Connect Discord and choose TroubleCouple Clubhouse.
  3. Press Send test.
  4. Post an announcement.
  5. Go live briefly → the alert appears in #live-now with @Stream Pings.
