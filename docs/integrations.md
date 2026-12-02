# TroubleCouple Hub: integrations

Status: proposal for review · Phase 1 · 28 Nov 2026
Scope v1: **Twitch** and **Discord**. YouTube, StreamElements and Kick are discussed at the end.

Platform details below reflect the Twitch Helix/EventSub and Discord API documentation as of late 2026. Each integration sits behind an interface in `TroubleCouple.Application/Abstractions` (`ITwitchApi`, `ITwitchEventSource`, `IDiscordGateway`) so tests and the Twitch CLI mock can replace them.

---

Default Discord channels decided on 28 Nov are listed in `open-decisions.md` §0 (go-live → #live-now, sessions → #looking-for-group, clips → #stream-clips, logs → #mod-log).

## 1. Twitch

### 1.1 Applications and tokens

One Twitch developer application per environment (dev, prod). Client secret only in server configuration.

| Token | How obtained | Used for | Stored |
|---|---|---|---|
| **Sign-in token** | OAuth authorization code + PKCE at `/api/auth/login/twitch`, scope `openid` (plus `user:read:email` if we want email, decision D2) | Identify the person | Not stored; discarded after reading the user id, login, display name, avatar |
| **Broadcaster token** | "Connect Twitch" (Settings, banners, first run), signed in as the `troublecouple` channel account | All channel reads/writes, EventSub WebSocket | `integrations` row, encrypted; refresh token rotated on every refresh |
| **App access token** | Client credentials | Public reads (clips, videos, categories, users) | In memory, renewed before expiry |

Twitch requires apps to validate user tokens hourly (`GET https://id.twitch.tv/oauth2/validate`). A Quartz job does this; a 401 or a failed refresh sets the integration to `error` ("Token expired on …"), raises an `integration_attention` notification (the minute job, ADR-016) and shows the amber banner.

### 1.2 Broadcaster scopes

Minimum set, mapped to the four permissions the connect modal already lists:

| Prototype permission line | Scopes |
|---|---|
| Read your stream status, schedule and analytics | `channel:read:subscriptions`, `moderator:read:followers`, `moderator:read:chatters` (only if decision D7b) |
| Create and edit scheduled streams | `channel:manage:schedule` (+ `channel:manage:broadcast` only if decision D8 pushes title/tags at go-live) |
| Read and manage clips | none needed to read clips and highlights (public data). `clips:edit` is requested for "Clip it" while live (D29, `POST /helix/clips`) |
| Moderate chat (timeouts, bans, AutoMod) | `moderator:manage:automod`, `moderator:manage:banned_users`, `channel:manage:vips`, `moderation:read`, `user:read:chat` (chat message counts) |

The integration card shows "6 permissions"; the real number is shown from the granted scope list.

### 1.3 Real-time events: EventSub over WebSocket

The `TwitchEventSubService` (hosted service) opens `wss://eventsub.wss.twitch.tv/ws`, receives a session id, creates subscriptions with the broadcaster token, handles `session_keepalive`, `session_reconnect` (follow the new URL) and `revocation`. Every notification carries a message id; we store it in `activity_events.source_event_id` (unique) so duplicates are ignored.

| Subscription | Drives |
|---|---|
| `stream.online` / `stream.offline` | Live state, match to planned stream, start/stop viewer poller, go-live Discord alert, `stream_stats` computation |
| `channel.update` | Category changes during a stream (category per sample) |
| `channel.follow` (v2) | Activity feed, followers gained, notification |
| `channel.subscribe`, `channel.subscription.message`, `channel.subscription.gift` | Activity feed (resub months, gifts), subscriber status on members, notification |
| `channel.raid` (to broadcaster) | "raided with 84 viewers" in the activity feed |
| `channel.raid` (from broadcaster) | Discord "When we raid another channel" alert |
| `channel.chat.message` | Chat per minute, member message counts, last seen (content not stored) |
| `automod.message.hold` / `automod.message.update` | Mod queue items and their expiry/resolution elsewhere |
| `channel.vip.add/remove`, `channel.moderator.add/remove` | Keep member roles correct when they change outside the hub |

Subscribed since Phase 8: `channel.follow`, `channel.subscribe`, `channel.subscription.message`, `channel.subscription.gift`, `channel.raid` (to the broadcaster), `channel.chat.message`, `automod.message.hold`, `automod.message.update`, `channel.vip.add/remove`, `channel.moderator.add/remove` (next to `stream.online/offline` and `channel.update`). `channel.ban` / `channel.unban` are **not** subscribed: bans made outside the hub are picked up by the 15-minute member sync (`GET /moderation/banned`), and bans made in the hub update the row at once. Chat messages only bump `chat_message_count`, `first_chat_at`, `last_chat_at` and `last_seen_at`; their text is never stored (D17).

Gaps and reconciliation: WebSocket does not replay missed messages. After any reconnect or app restart the service reconciles: `Get Streams` (are we live?), recent followers page, subscription totals, VIP/moderator lists. `user.authorization.revoke` is webhook-only, so revocation is detected through the hourly token validation instead.

### 1.4 Polling and sync jobs

| Job | Endpoint | Schedule | Notes |
|---|---|---|---|
| Live viewer poller | `GET /helix/streams?user_id=` | every 60 s while live | Writes `stream_viewer_samples`; pushes `liveStats` over SignalR. This is the **only** source of viewer history (Twitch has no historical viewer API) |
| Clip sync | `GET /helix/clips?broadcaster_id=&started_at=` | every 5 min (last 48 h window) + "Sync from Twitch" | New clips → `processing` hub status, notification, optional #clips post |
| Clip view refresh | `GET /helix/clips?id=` (100 per call) | hourly for clips under 30 days old, daily otherwise | Triggers the "1,000 views" Discord alert once |
| Highlights | `GET /helix/videos?user_id=&type=highlight` | every 30 min | Stored as `clips.kind = highlight` |
| Follower snapshot | `GET /helix/channels/followers?broadcaster_id=` (`total`) | daily 00:05 local | `channel_daily_stats` |
| Subscriber snapshot | `GET /helix/subscriptions?broadcaster_id=` (`total`) | daily | |
| Chatter sampling (D7b) | `GET /helix/chat/chatters` | every 5 min while live | Estimates watch time per member; only chatters that are in the chatter list |
| Token validation | `GET /oauth2/validate` | hourly | Required by Twitch |

All calls go through a typed `HttpClient` with the standard resilience handler (retry with jitter on 5xx/429, circuit breaker, timeout). Rate limit headers (`Ratelimit-Remaining`) are respected; our volume is far below the default 800 points per minute.

### 1.5 Writes to Twitch (through the outbox)

| Hub action | Twitch call |
|---|---|
| Schedule stream / publish draft | `POST /helix/schedule/segment` (start_time, timezone `Europe/Amsterdam`, duration 30–1380, is_recurring false, category_id, title ≤ 140) |
| Edit stream | `PATCH /helix/schedule/segment?id=` |
| Cancel stream | `PATCH … is_canceled=true` |
| Delete stream | `DELETE /helix/schedule/segment?id=` (after the 24 h Undo window for soft delete, or immediately with recreate on Undo, decision D16) |
| Allow / deny held message | `POST /helix/moderation/automod/message` (`ALLOW` / `DENY`) |
| Timeout (10 min) / ban | `POST /helix/moderation/bans` (duration or none) |
| Unban | `DELETE /helix/moderation/bans` |
| Give / remove VIP | `POST` / `DELETE /helix/channels/vips` |

Known limits that affect the design:

- The **schedule API needs an Affiliate or Partner channel**. Description and tags are not part of a schedule segment; they stay in the hub (decision D8).
- **Drafts** never call Twitch, as designed.
- **Twitch tags** (channel tags) allow up to 10 tags, 25 characters, **letters and numbers only, no spaces**. "Viewer games" would be rejected if we ever push tags.
- **No likes on clips**, no API to **create highlights** from a VOD, no **retention**, **average watch time** or **when followers are online** data (decisions D4, D5, D9).

### 1.6 Testing Twitch

- Unit/integration tests run against WireMock.Net stubs built from recorded Helix responses.
- The Twitch CLI `mock-api` (compose profile `mock`) serves a fake Helix for local development without a real channel; `twitch event trigger` / `twitch event websocket` simulate EventSub messages (follow, raid, stream.online).
- One manual end-to-end checklist against a real test channel per release.

---

## 2. Discord

### 2.1 Application, bot and OAuth

One Discord application per environment with a bot user ("TC Bot"). Bot token and client secret only in server configuration.

| Flow | Scopes | Purpose |
|---|---|---|
| Sign in with Discord (invited moderators) | `identify` | Identify the person; must match an invitation |
| Connect Discord, step 1 | `identify guilds` | List servers where the user has Manage Server (the prototype's "Choose a server" step) |
| Connect Discord, step 2 | `bot applications.commands` with `guild_id=<chosen>&disable_guild_select=true&permissions=<int>` | Add TC Bot to the chosen server |

### 2.2 Bot permissions

Requested explicitly (never Administrator):

| Permission | Needed for |
|---|---|
| View Channels, Read Message History | Channel list, recent messages, counts |
| Send Messages, Embed Links, Attach Files | Go-live alerts, announcements, clip feed, session posts |
| Mention Everyone | Only if the @everyone mention option stays (it requires confirmation) |
| Manage Roles | Giving the VIP role, Winter Champ-style reward roles (role must sit below the bot's role) |
| Moderate Members | Timeouts |
| Ban Members | Bans |
| Manage Channels | Slow mode in #general |
| Manage Server | AutoMod rules, verification level, raid protection settings |
| Manage Events | Discord scheduled events for community events |
| Manage Messages | Only if the caps filter is enforced by the bot (decision D11) |

### 2.3 Gateway

`DiscordBotService` (hosted service) runs a Discord.Net `DiscordSocketClient` with these intents:

| Intent | Privileged | Used for |
|---|---|---|
| `Guilds` | no | Server, channels, roles cache |
| `GuildMembers` | **yes** | Joins/leaves this week, member count, welcome messages, member linking |
| `GuildMessages` | no | Message counts per channel and per day |
| `MessageContent` | **yes** | Only for "Recent messages" text and a bot-side caps filter. Without it the feed would show only author/channel (decision D17) |
| `GuildVoiceStates` | no | "7 in voice" per voice channel |
| `GuildScheduledEvents` | no | Keep community events in sync |
| `AutoModerationExecution` | no | AutoMod hold counts in the moderation tiles |
| `GuildPresences` | **yes, avoided** | Not requested. "Online now" uses `approximate_presence_count` from `GET /guilds/{id}?with_counts=true` every 5 minutes |

Privileged intents are a toggle in the Developer Portal for bots in fewer than 100 servers; no verification needed.

As built (Phase 7, ADR-013): Discord.Net is used for the gateway only; REST calls are a hand-written client (`DiscordApi`) so tests can stub them. Without `Discord__BotToken` the bot stays offline and the connect button explains the setup. A gateway event is counted per channel per workspace-local day and flushed every minute; the server, channels and roles are refreshed every 5 minutes. Role member counts come from `GET /guilds/{id}/roles/member-counts`, or from the gateway member cache when Discord does not offer it. A 401, or a 403 "Missing Access" while the server itself no longer answers, turns the integration amber (a 403 for one hidden channel says "TC Bot cannot see this channel…" instead, and the bot keeps running); a successful refresh ends the error state. Posts carry a `nonce` with `enforce_nonce`, so a retry after a lost answer is not posted twice. Gateway events from any server other than the connected one are ignored; they pass through one bounded queue (2,000 events, oldest dropped) with a single reader. Thread messages count for their parent channel. Members who may manage messages (and the owner) are never caught by the caps filter, and no welcome messages go out while joins are locked for a raid. The schedule post is also refreshed when going live or offline and once a day; a go-live alert lost between two saves is queued on the next delivery. A rendered post longer than 2,000 characters is cut with "…". The 1,000-view alert is only sent for Published clips; clips that passed 1,000 views earlier are marked as done. Before this, ("TC Bot lost access to the server. Reconnect Discord in Settings."); a 429 is retried after `retry_after` without using up an outbox attempt.

"Restart bot" disposes and reconnects the client. Version, uptime and gateway latency come from the client. "View logs" shows the bot's recent actions from `audit_log` (commands are not part of the design, decision D13).

### 2.4 Features and how they map to Discord

| Hub feature | Discord mechanism |
|---|---|
| Go-live alert | On `stream.online`: post embed in the configured channel with the rendered template, `allowed_mentions` limited to the chosen role. Thumbnail = Twitch stream thumbnail URL |
| Schedule change post (#stream-schedule) | One bot message listing the next 7 days, edited when the schedule changes (queued after the 7-second Undo window, merged while one is pending; a deleted post is posted again) |
| Clip feed to #clips | Post when the team sets a clip to **Published** (once per clip, D32), and when it passes 1,000 views if enabled. Share to Discord posts any clip on demand; uploads attach the mp4 within the server's file limit |
| Raid alert | On outgoing `channel.raid` |
| Welcome messages | On member join, post in #welcome. The welcome text is not designed yet (decision D13) |
| Subscriber role sync | Recommended: use **Discord's built-in Twitch integration** (Server Settings → Integrations → Twitch), which creates the managed "Twitch Subscriber" role. The hub shows it as "Synced with Twitch" and does not reimplement it (decision D7c) |
| Birthday shout-outs | No birthday data exists in the design; module stays off until specified (decision D13) |
| Announcements | `POST /channels/{id}/messages` with embed |
| Community events | `POST /guilds/{id}/scheduled-events` (external or voice type) |
| Gaming sessions | Post in the session channel (#looking-for-group by plain name, open-decisions §0) with **Join** / **Leave** buttons (custom ids `session:{id}:join` / `session:{id}:leave`); no mentions in the post. The gateway receives `INTERACTION_CREATE` and the answer goes straight over REST within 3 s, ephemeral: "You're in. See you at {HH:mm}!", "Added to the waitlist, number {n}. We'll DM you if a slot opens.", "You're already in.", "You left the session.", "You weren't in this session.", "This session is for subscribers." / "for VIPs and mods.", "This session was cancelled." / "already started.". Audience comes from `discord_roles` names, never hard-coded ids. Post edits, the promotion DM ("A slot opened in **{title}** … You're in!") and the reminder (one reply to the post 30 minutes before start, mentioning exactly the joined Discord players) go through the outbox. A DM that fails (closed DMs, 50007) is logged and not retried |
| Roles from the hub | Create, edit and delete roles (name, color, hoist, mentionable) on Discord directly from the Roles card, so the team sees Discord's answer. New roles get no permissions. Managed roles, @everyone and roles at or above TC Bot's highest role are refused before calling Discord |
| Timeouts / bans on Discord | `PATCH /guilds/{id}/members/{user}` (`communication_disabled_until`) / `PUT /guilds/{id}/bans/{user}`, only when the member's Discord account is linked |
| AutoMod filter | Discord AutoMod rule with the keyword preset (slurs) and a custom keyword list; action: block + alert to a mod channel |
| Block unknown links | AutoMod keyword rule with a URL regex, exempt roles Moderators, VIP, Twitch Subscriber |
| Excessive caps (> 70 %) | Not expressible as an AutoMod regex. Needs a bot-side filter (MessageContent + Manage Messages), decision D11 |
| Raid protection | Discord's native security actions (pause joins/invites) when > 30 joins per minute, detected by the bot from `GUILD_MEMBER_ADD` |
| Slow mode in #general | Channel `rate_limit_per_user = 10` |
| Verification level | Guild `verification_level` |
| "Held for review" on Discord | **Not possible**: Discord AutoMod blocks messages but cannot release them later. The review queue is Twitch-only; Discord blocks show as counts (decision D11) |

### 2.5 Linking Twitch and Discord identities (decision D7)

"One list across Twitch and Discord" and "applied on Twitch and Discord" need to know which Discord user is which Twitch viewer. Options:

1. **Manual linking** by the team in the member drawer (simple, accurate, slow).
2. **Self-service**: members run `/link` in Discord, which opens Discord OAuth with the `connections` scope; if their Discord account shows a verified Twitch connection, we link automatically. Accurate and scalable; one extra flow.
3. **Name matching**: same name on both platforms. Fast but unreliable; only as a suggestion.

Recommendation: 2 with 1 as fallback, 3 only as a suggestion in the drawer. Until linked, a person appears as two rows (Twitch-only and Discord-only).

### 2.6 Testing Discord

- Bot handlers are thin and call Application services; the services are unit tested.
- Embed and template rendering are pure functions with snapshot tests.
- A private test server is used for manual checks per release.

---

## 3. Email (supporting service)

**Decided 28 Nov (D18b): no email in v1.** The section below applies when email is added later.


Needed for the "Email" column of the notification matrix and the weekly performance report. Password reset email disappears if decision D2 removes local passwords.

- Development: Mailpit container catches everything.
- Production: an SMTP/transactional provider (decision D18). `IEmailSender` abstraction, templates in Razor or plain text.

---

## 4. YouTube, StreamElements, Kick

| Provider | Prototype | Finding | Recommendation |
|---|---|---|---|
| YouTube | "Upload highlights to your YouTube channel automatically" | YouTube Data API `videos.insert` needs the video file, and Twitch offers **no official API to download highlight/VOD files**. Automatic upload is therefore not possible with official APIs | Keep the card visible but mark it not available in v1, or drop it (decision D4b) |
| StreamElements (**decided D4b c: build in v1**) | "Alerts, tips and loyalty points shown alongside Twitch data", shown in error state | No page in the design displays tips or loyalty points, so there is nothing to build against yet | Defer until a screen uses the data (decision D4b) |
| Kick | "Unavailable · planned for 2027" | Display only | Show the static card as designed |

---

## 5. Failure handling (all integrations)

- **Read failures:** pages show the last synced data with the warning banner ("You are looking at data from the last sync (today, 14:32)").
- **Write failures:** saved locally, outbox retries with backoff (1 min, 5 min, 15 min, 1 h, then failed). A failed item shows on the stream/announcement and raises a notification. "Sync now" retries immediately.
- **Token problems:** integration state `error`, amber card with reason and Reconnect, sidebar pill, Settings badge, banner on Twitch pages.
- **Disconnect:** stops jobs and gateway for that provider, revokes tokens (`POST https://id.twitch.tv/oauth2/revoke`; for Discord, the bot leaves the server only if the user chooses so).
