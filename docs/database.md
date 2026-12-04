# TroubleCouple Hub: database

Status: proposal for review · Phase 1 · 28 Nov 2026
Engine: PostgreSQL 17 · Access: EF Core 10 + Npgsql · Naming: `snake_case` (EFCore.NamingConventions)

## 1. Conventions

- Primary keys `uuid` (UUID v7 generated in .NET, so inserts stay index-friendly). Platform ids (Twitch user id, Discord snowflake) are stored as `text` in their own unique columns, never as PKs.
- All timestamps `timestamptz` in UTC. Calendar dates for rollups are `date` in the workspace time zone (Europe/Amsterdam).
- Enums stored as `text` with a check constraint (readable in SQL, safe to extend). Mapped to C# enums.
- `created_at`, `updated_at` on every mutable table, set by an EF `SaveChanges` interceptor. Optimistic concurrency via PostgreSQL `xmin` on entities edited in forms (streams, sessions, settings).
- Soft delete (`deleted_at`) only where the design offers Undo (streams). Global query filter hides soft-deleted rows; a job purges them after 24 hours.
- Lists of short strings (tags) as `text[]`; provider payloads we keep for debugging as `jsonb`.
- **Migrations:** EF Core migrations in `TroubleCouple.Infrastructure/Persistence/Migrations`, one migration per feature slice, reviewed in PRs. Applied automatically in development; in production applied by a one-off `migrate` container (idempotent SQL bundle via `dotnet ef migrations bundle`) before the new API starts. Never edit a migration that has been applied anywhere.
- **Single workspace.** The hub serves one channel and one server. There is a `workspace` table with exactly one row (settings, time zone), but other tables do not carry a `workspace_id`. This keeps queries simple; multi-tenant is a non-goal.

## 2. Entity overview

```
Identity & team                     Integrations                    Content
──────────────────                  ─────────────                   ───────
users ─┬─ user_logins (Identity)    integrations                    categories
       ├─ user_roles (Identity)     outbox_messages                 streams ─┬─ stream_viewer_samples
       ├─ user_permissions                                                   ├─ stream_stats (1:1)
       ├─ user_preferences (1:1)    Discord                                  └─ clips (n:1, nullable)
       ├─ notification_preferences  ───────                         clips
       ├─ notifications             discord_guild (1 row)
       └─ invitations (sent)        discord_channels                Community
workspace (1 row)                   discord_roles                   ─────────
audit_log                           discord_notification_settings   community_members ─┬─ member_notes
                                    discord_bot_modules                                ├─ moderation_queue_items
Sessions & events                   discord_moderation_settings                        ├─ moderation_actions
─────────────────                   discord_announcements                              ├─ activity_events
gaming_sessions ── session_participants ── community_members                           └─ session_participants
community_events (optional links to streams / gaming_sessions)

Analytics rollups: channel_daily_stats, discord_daily_stats, discord_channel_daily_stats
Infrastructure: data_protection_keys, qrtz_* (Quartz job store)
```

## 3. Tables

### 3.1 Identity, team and preferences

**users** (extends ASP.NET Core Identity `IdentityUser<Guid>`; password columns stay null, decision D2)

| Column | Type | Notes |
|---|---|---|
| id | uuid PK | |
| display_name | text, 1–25 | Profile |
| email | text, nullable | Identity; used for email notifications |
| avatar_path | text, nullable | Uploaded override; null = use Twitch avatar |
| twitch_avatar_url | text, nullable | Synced at sign-in |
| bio | text ≤ 300 | |
| language | text (`en`, `nl`) | |
| time_zone | text (IANA) | default `Europe/Amsterdam` |
| pronouns | text ≤ 20, nullable | |
| team_role | text (`owner`, `co_owner`, `moderator`) | Also mirrored to Identity roles for policies |
| community_member_id | uuid FK → community_members, nullable, unique | Links a team member to their own community identity (so "Joined by me" works) |
| last_sign_in_at | timestamptz | |
| security_stamp etc. | Identity columns | |

**user_logins**: Identity table; `login_provider` (`Twitch`, `Discord`) + `provider_key` (platform user id) unique.

**user_permissions**: `user_id` FK, `area` text (`clips`, `community`, `discord`, `sessions`, `analytics`), PK (user_id, area). Only used for moderators.

**invitations**

| Column | Type | Notes |
|---|---|---|
| id | uuid PK | |
| provider | text (`twitch`, `discord`) | |
| platform_login | text | Twitch username 4–25 `[A-Za-z0-9_]` or Discord username |
| platform_user_id | text, nullable | Resolved via Helix `Get Users` when created |
| team_role | text | `co_owner` or `moderator` |
| areas | text[] | Moderator areas |
| invited_by_user_id | uuid FK → users | |
| expires_at | timestamptz | created + 7 days |
| accepted_at, revoked_at | timestamptz, nullable | |

Unique partial index on (provider, lower(platform_login)) where accepted_at and revoked_at are null.

**user_preferences** (1:1 users): `theme` (`midnight`, `oled`), `accent` (`purple`, `blue`, `cyan`, `magenta`), `density` (`comfortable`, `compact`), `sidebar_collapsed` bool, `quiet_hours_enabled` bool, `quiet_hours_start` time (01:00), `quiet_hours_end` time (09:00), `dm_recipient_ids` text[] (D33).

**notification_preferences**: `user_id`, `event_type` (8 values: `stream_starts_soon`, `new_follower`, `new_subscriber`, `new_clip`, `automod_held`, `session_joined`, `integration_attention`, `weekly_report`), `channel` (`in_app`, `email`, `discord_dm`), `enabled`. PK (user_id, event_type, channel). Seeded with the prototype's defaults.

**notifications**: `id`, `user_id` FK, `type`, `icon`, `title` (plain text with optional bold spans as structured `jsonb` rather than HTML), `link`, `dedupe_key`, `in_app`, `created_at`, `read_at`. Index (user_id, created_at desc), partial index where read_at is null, unique (user_id, dedupe_key).

**workspace** (1 row): `name` (TroubleCouple), `time_zone`, `twitch_channel_login`, `created_at`.

**audit_log**: `id`, `user_id` nullable (null = system), `action` text, `entity_type`, `entity_id`, `details` jsonb, `occurred_at`. Index on occurred_at desc. Append-only (no update/delete grant for the app role in production).

### 3.2 Integrations and outbox

**integrations**

| Column | Type | Notes |
|---|---|---|
| provider | text PK (`twitch`, `discord`, `youtube`) | Kick is display-only, no row. StreamElements was dropped (D4b, migration `DropStreamElements`) |
| state | text (`connected`, `disconnected`, `error`) | `unavailable` is a UI constant |
| external_account_id | text | Twitch broadcaster id / Discord guild id |
| external_account_name | text | `troublecouple` / `TroubleCouple Clubhouse` |
| scopes | text[] | Granted scopes |
| access_token_protected | text | Data Protection ciphertext |
| refresh_token_protected | text, nullable | |
| token_expires_at | timestamptz | |
| connected_by_user_id | uuid FK → users | |
| connected_at, last_sync_at | timestamptz | |
| last_error_code, last_error_message | text, nullable | Shown on the card ("Token expired on 27 Nov") |

**outbox_messages**

| Column | Type | Notes |
|---|---|---|
| id | uuid PK | |
| type | text | e.g. `twitch.schedule.upsert`, `discord.message.post` |
| aggregate_type, aggregate_id | text, uuid | Links back to the stream/session/announcement for sync status |
| payload | jsonb | |
| status | text (`pending`, `processing`, `succeeded`, `failed`) | |
| attempts | int | |
| next_attempt_at | timestamptz | Exponential backoff |
| last_error | text | |
| created_at, processed_at | timestamptz | |

Index (status, next_attempt_at) where status in ('pending','failed'). Processor claims rows with `FOR UPDATE SKIP LOCKED`.

### 3.3 Streams and analytics

**categories**: `id` uuid PK, `twitch_category_id` text unique, `name`, `box_art_url`, `last_seen_at`. Filled from Helix `Search Categories` / `Get Games` as they are used. The form's Category select searches Twitch; GameArt is generated from `name`.

**streams**

| Column | Type | Notes |
|---|---|---|
| id | uuid PK | |
| title | text 1–140 | |
| category_id | uuid FK → categories | |
| starts_at | timestamptz | Planned start (UTC) |
| duration_min | int 60–720 | |
| status | text (`draft`, `scheduled`, `live`, `ended`, `cancelled`) | State machine in Domain |
| description | text ≤ 300 | Hub-only (Twitch schedule has no description) |
| tags | text[] ≤ 10 | Hub-only unless decision D8 |
| post_discord_alert | bool | |
| cancel_reason | text, nullable | "Cancelled: both down with the flu" |
| twitch_segment_id | text, nullable | Twitch schedule segment |
| twitch_stream_id | text, nullable, unique | Set when the stream goes live |
| actual_started_at, actual_ended_at | timestamptz, nullable | From EventSub |
| sync_status | text (`not_synced`, `pending`, `synced`, `failed`) | Derived from outbox for display |
| discord_schedule_message_id | text, nullable | Post in #stream-schedule |
| created_by_user_id | uuid FK → users | |
| deleted_at | timestamptz, nullable | Soft delete for Undo |
| xmin | concurrency token | |

Indexes: (starts_at) where deleted_at is null; (status, starts_at).

Matching live broadcasts to planned streams: on `stream.online`, pick the `scheduled` stream whose planned start is within −60/+120 minutes; otherwise create a new `streams` row with status `live` (unplanned stream). Decision D10 confirms the window.

**stream_viewer_samples** (one row per minute while live)

| Column | Type | Notes |
|---|---|---|
| stream_id | uuid FK → streams | |
| sampled_at | timestamptz (truncated to minute) | |
| viewer_count | int | Helix `Get Streams` |
| chat_messages | int | Messages counted in that minute (EventSub `channel.chat.message`) |
| category_id | uuid FK, nullable | Category at that minute (streams can switch game) |

PK (stream_id, sampled_at). About 200 rows per stream, ~40k per year: no partitioning needed. Retention: keep for 13 months, then delete (rollups remain).

**stream_stats** (1:1 streams, computed when the stream ends and recomputable): `avg_viewers` numeric, `peak_viewers` int, `followers_gained` int, `chat_messages` int, `minutes_live` int, `computed_at`. Feeds every per-stream chart and "Best streams".

**channel_daily_stats**: `date` PK, `followers_total`, `subscribers_total`, `followers_gained`, `minutes_streamed`. Daily snapshot job (00:05 local). Feeds Community KPIs and Community growth.

### 3.4 Clips

**clips**

| Column | Type | Notes |
|---|---|---|
| id | uuid PK | |
| kind | text (`clip`, `highlight`, `upload`) | Clip = Helix clip; highlight = Helix video of type `highlight`; upload = an mp4 the team uploaded (D31), file at `{Media:Root}/{id}.mp4`, `twitch_id` = `upload:{id}` |
| twitch_id | text unique | Clip id or video id |
| title | text | |
| category_id | uuid FK, nullable | |
| creator_member_id | uuid FK → community_members, nullable | Clipper. **Added with the Community phase** (not in the Phase 6 migration) |
| creator_name | text | Denormalised for display ("Clipped by pixelpanda_") |
| stream_id | uuid FK → streams, nullable | Via `video_id`/timestamp match |
| created_at_twitch | timestamptz | |
| duration_sec | int | |
| view_count | int | Refreshed by sync |
| views_first_24h | int | Decision D5: the view count while the clip is under 24 h old, frozen after; "Fastest start" sort |
| game_name | text, nullable | Denormalised for search and display |
| video_id | text, nullable | The VOD a clip was cut from; for a highlight, its own video id (used to delete it, D6) |
| thumbnail_url, url | text | From Twitch |
| hub_status | text (`published`, `processing`, `draft`, `archived`) | Hub review workflow; `processing` set by sync for new clips until reviewed (decision D6) |
| views_milestone_notified_at | timestamptz, nullable | For "clip gets 1,000 views" alert (once per clip). **Added with the Discord phase** |
| discord_posted_at | timestamptz, nullable | When the clip feed posted it (once, on Published). Share to Discord posts regardless |
| last_synced_at | timestamptz | |

Indexes: (created_at_twitch desc), (hub_status), unique (twitch_id), GIN trigram on title for search (`pg_trgm`). No `like_count`: Twitch has no likes (D5).

### 3.5 Community and moderation

**community_members** (people in the community, not hub users)

| Column | Type | Notes |
|---|---|---|
| id | uuid PK | |
| twitch_user_id | text unique, nullable | |
| twitch_login, twitch_display_name | text, nullable | |
| discord_user_id | text unique, nullable | |
| discord_username | text, nullable | |
| link_source | text, nullable (`manual`) | How Twitch and Discord identities were linked. Only `manual` is written (decision D7); a Discord member is one row until linked, then merged into the Twitch row |
| followed_at | timestamptz, nullable | "Since" |
| is_subscriber | bool, sub_tier text, sub_months int | |
| is_vip, is_moderator, is_banned | bool | Cached from Twitch |
| banned_at | timestamptz, nullable | |
| joined_discord_at | timestamptz, nullable | |
| chat_message_count | int | Counted from chat ingestion |
| first_chat_at | timestamptz, nullable | First chat message the hub saw; "new chatters this month" on the Active chatters KPI |
| last_chat_at | timestamptz, nullable | Last chat message; "Active chatters (30d)" counts members with `last_chat_at` in the last 30 days |
| watch_minutes_estimate | int | From chatter-list sampling (decision D7b) |
| last_seen_at | timestamptz | Last chat/presence |
| created_at, updated_at | | |

Display role (Moderator > VIP > Subscriber > Follower, Banned overrides; Discord for a Discord-only member, Viewer for a Twitch member without `followed_at`) is derived, not stored. Indexes: trigram on twitch_login and discord_username; (last_seen_at desc).

**member_notes**: `id`, `member_id` FK, `author_user_id` FK, `body` ≤ 500, `created_at`. Team-only.

**moderation_queue_items**

| Column | Type | Notes |
|---|---|---|
| id | uuid PK | |
| platform | text (`twitch`) | Discord cannot hold-and-release (decision D11) |
| external_message_id | text unique | AutoMod message id |
| member_id | uuid FK, nullable | |
| author_name | text | |
| message_text | text | Needed to review; purged 30 days after resolution |
| reason | text | "Harassment, level 2" |
| held_at | timestamptz | |
| status | text (`pending`, `allowed`, `denied`, `expired`) | Twitch expires holds after a few minutes |
| resolved_by_user_id | uuid FK, nullable; resolved_at | |

**moderation_actions**: `id`, `member_id` FK, `platform` (`twitch`, `discord`), `action` (`timeout`, `ban`, `unban`, `vip_add`, `vip_remove`, `message_deny`), `duration_sec`, `reason`, `performed_by_user_id` (null = AutoMod/system), `performed_at`, `result` (`succeeded`, `failed`), `error`. Feeds the "Timeouts / Bans / AutoMod holds this week" tiles.

**activity_events**: `id`, `type` (`follow`, `subscribe`, `resubscribe`, `gift_subs`, `raid`, `discord_join`), `member_id` FK nullable, `actor_name`, `data` jsonb (months, count, viewers), `occurred_at`, `source_event_id` text unique (EventSub message id, for idempotency). Index (occurred_at desc). Also used to compute followers gained per stream.

### 3.6 Gaming sessions and community events

**gaming_sessions**

| Column | Type | Notes |
|---|---|---|
| id | uuid PK | |
| category_id | uuid FK → categories | The game |
| title | text 1–80 | |
| starts_at | timestamptz | |
| platform | text (`pc`, `cross_play`, `playstation`, `xbox`, `switch`, `browser`) | |
| max_players | int 2–32 | |
| host_user_id | uuid FK → users | |
| voice_channel_id | text | Discord snowflake |
| audience | text (`everyone`, `discord_members`, `subscribers`, `vips_and_mods`) | |
| notes | text ≤ 500 | |
| status | text (`scheduled`, `cancelled`, `completed`) | Open/soon/full are computed |
| result_text | text ≤ 200, nullable | Past sessions table (decision D12) |
| mvp_participant_id | uuid FK → session_participants, nullable | A player of this session (a Discord member or a hub user) |
| discord_message_id | text, nullable | Post in the session channel (#looking-for-group) with Join buttons |
| reminder_sent_at | timestamptz, nullable | Set once, 30 minutes before start |
| revision | int | The `ETag`; bumped by edit, cancel and result (xmin would also move when the outbox stores the post id) |

**session_participants**: `id` uuid PK (made in the Domain), `session_id` FK, `member_id` FK → community_members nullable, `user_id` FK → users nullable, `status` (`joined`, `waitlisted`), `waitlist_position` int nullable, `joined_at`, `source` (`hub`, `discord`). A check makes exactly one of `member_id` / `user_id` set: a community member joins from Discord, a team member joins in the hub as a hub user (the channel's own account is never a community member). Unique (session_id, member_id) and (session_id, user_id), each filtered to non-null. Capacity is enforced in the Domain inside a transaction that locks the session row (`SELECT … FOR UPDATE`), so two simultaneous joins cannot overfill it.

**community_events**: `id`, `name` 1–80, `type` (`discord_event`, `stream_event`, `gaming_session`), `starts_at`, `stream_id` FK nullable, `gaming_session_id` FK nullable, `discord_scheduled_event_id` text nullable, `created_by_user_id`. "Upcoming community events" on the Overview reads this table.

### 3.7 Discord

**discord_guild** (1 row): `guild_id`, `name`, `icon_url`, `boost_tier`, `boost_count`, `created_at_discord`, `member_count`, `approximate_presence_count`, `refreshed_at`.

**discord_channels**: `channel_id` PK text, `name`, `type` (`text`, `voice`, `announcement`, `stage`, `category`), `parent_category`, `position`, `voice_member_count` (live, from voice states), `updated_at`.

**discord_roles**: `role_id` PK text, `name`, `color`, `member_count`, `position`, `managed` bool, `hoist` bool, `mentionable` bool, `synced_with_twitch` bool.

**discord_notification_settings** (1 row): `on_go_live`, `on_schedule_change`, `on_clip_views`, `on_raid` bools; one channel per feature: `go_live_channel_id`, `schedule_channel_id`, `clip_channel_id`, `welcome_channel_id`, `log_channel_id` (bot tests, bot log, AutoMod alerts); `mention` (`role:<id>`, `everyone`, `none`), `template` ≤ 2,000, `welcome_template` ≤ 2,000 (D13, variable `{member}`), `schedule_message_id` (the one #stream-schedule post the bot edits). Ids of channels or roles that disappear from the server are cleared by the next refresh.

**discord_bot_modules** (1 row): `go_live_alerts`, `clip_feed`, `welcome_messages`, `subscriber_role_sync`, `birthday_shoutouts` bools.

**discord_moderation_settings** (1 row, all off until the team turns a tool on): `automod_filter`, `block_unknown_links`, `caps_filter`, `raid_protection`, `slow_mode_general` bools, `verification_level` 1–3, plus the Discord AutoMod rule ids we created (`automod_rule_ids` jsonb) so we update rather than duplicate.

**discord_announcements**: `id`, `channel_id`, `mention`, `message` ≤ 2,000, `posted_by_user_id`, `status` (`pending`, `posted`, `failed`), `discord_message_id`, `error`, `idempotency_key` (unique per user: a double submit returns the first row), `created_at`, `posted_at`.

**discord_daily_stats**: `date` PK (workspace time), `member_count`, `joins`, `leaves`, `messages`, `automod_blocks`; written by TC Bot every minute. **discord_channel_daily_stats**: (`date`, `channel_id`) PK, `messages`. Message content is not stored, except the last few for "Recent messages" which are held in memory by the bot (decision D17).

### 3.8 Infrastructure tables

- `data_protection_keys`: EF Core Data Protection key ring (`PersistKeysToDbContext`).
- `qrtz_*`: Quartz.NET job store (created by its own SQL script, wrapped in a migration).

## 4. Relationships summary

| From | To | Cardinality | On delete |
|---|---|---|---|
| users | user_preferences | 1 : 1 | cascade |
| users | notifications, notification_preferences, user_permissions | 1 : n | cascade |
| users | community_members | 0..1 : 0..1 | set null |
| streams | stream_stats | 1 : 0..1 | cascade |
| streams | stream_viewer_samples | 1 : n | cascade |
| streams | clips | 0..1 : n | set null |
| categories | streams, clips, gaming_sessions | 1 : n | restrict |
| community_members | member_notes, moderation_actions, activity_events, moderation_queue_items | 1 : n | restrict (keep history) |
| gaming_sessions | session_participants | 1 : n | cascade |
| community_members | session_participants | 1 : n | restrict |
| community_events | streams / gaming_sessions | n : 0..1 | set null |

## 5. Seed data

- Migrations seed only reference data: the single `workspace` row, default notification preferences template, default Discord settings rows, the default go-live template (`Hey {role}! {streamer} is live: **{title}** ({game}). Come hang out 💜`).
- A separate development seeder (`make seed`, never in production) loads the prototype's sample streams, clips, members, sessions and history so UI work and Playwright visual tests have the same data as the prototype.

## 6. Data retention and backups

| Data | Retention (proposal, decision D17) |
|---|---|
| stream_viewer_samples | 13 months |
| moderation queue message text | 30 days after resolution |
| activity_events | 24 months |
| audit_log | 24 months |
| notifications | 90 days |
| soft-deleted streams | 24 hours |

Enforced by `RetentionJobs` once a day (Phase 11): held messages keep their row, only the text is erased, and only
30 days after they were resolved; a pending message keeps its text.

Nightly `pg_dump` (compressed, 14 daily + 8 weekly copies) to a volume outside the database container; restore tested once per release.

### Query plans (Phase 11, 4 Dec 2026)

Checked with `EXPLAIN (ANALYZE, BUFFERS)` on a throwaway database seeded by `server/scripts/seed-year-of-samples.sql`
(300 ended streams over two years, 72,000 viewer samples).

| Query | Plan | Time |
|---|---|---|
| Analytics rows for 30 days (`AnalyticsService.RowsAsync`) | Index scan `ix_streams_starts_at`, hash joins to stats and categories | 0.2 ms |
| Streams with samples, last 90 days (retention curve) | Index scan `ix_streams_starts_at` + index-only scan on the samples primary key | 0.3 ms |
| Samples of the last 12 streams (retention curve) | Bitmap index scan on the samples primary key | 1.1 ms |
| Retention delete of samples older than 13 months | Was a sequential scan of the whole table; **new index `ix_stream_viewer_samples_sampled_at`** (migration `ViewerSampleTimeIndex`) | 19.4 → 13.7 ms deleting 33,600 rows; a day with nothing to delete no longer reads the table |

The analytics queries need no new indexes: the existing `(status, starts_at)` and filtered `starts_at` indexes on
`streams` and the `(stream_id, sampled_at)` primary key on the samples cover them.
