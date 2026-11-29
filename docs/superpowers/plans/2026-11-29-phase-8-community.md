# Phase 8: Community and moderation, implementation plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:**
- Held AutoMod messages can be allowed or denied from the hub, and the result is visible on Twitch.
- One member list across Twitch and Discord with a drawer per person: notes, VIP, timeout, ban and unban, and manual linking (D7).
- A live activity feed, community KPIs, moderation tiles, and community events (with a Discord scheduled event).

**Architecture:**
- **Members:** `community_members` rows are built from:
  - Twitch: followers, subscribers, VIPs, moderators and bans, through a `CommunitySyncService` every 15 minutes plus at start
  - Discord: guild members, through REST `GET /guilds/{id}/members`

  EventSub keeps them current between syncs. Chat messages only bump counters and `last_seen_at` (text is never stored, D17). Watch minutes come from chatter sampling every 5 minutes while live (D7b).
- **AutoMod queue:** EventSub `automod.message.hold` / `automod.message.update` fill `moderation_queue_items`. Allow and Deny call Twitch **directly**, because a hold expires within minutes and the team needs the answer now. Deny also times the author out for 10 minutes.
- **Member actions** (VIP, timeout, ban, unban) also call Twitch directly and are logged in `moderation_actions`. When the member is linked to Discord, the Discord half goes through the outbox (`discord.member.action`), best effort.
- **Realtime:** a new `communityChanged` SignalR message makes the page, the queue and the nav badge refresh.
- **Frontend:** `features/community/` holds the page, the member drawer and the event modal. The Overview's "Upcoming community events" reads the events API.

**Tech Stack:** existing. No new dependencies, and no new Twitch scopes: all 12 broadcaster scopes from Phase 7 cover this phase.

**Spec:**
- `docs/development-roadmap.md` Phase 8
- `docs/api.md` §8
- `docs/database.md` §3.5, §3.6 (`community_events`), §6 retention
- `docs/integrations.md` §1.2–1.4 (scopes, EventSub list, chatter sampling) and §2.4–2.5 (Discord timeouts and bans, linking)
- decisions D7 (manual linking only), D7b (watch hours estimated from chatters), D11 (Twitch-only review queue), D16 (Undo pattern), D17 (no chat text; held messages kept 30 days after resolution)
- `docs/design-analysis.md` (`/community`, member drawer, create event)
- prototype: `P.community`, `memberRows`, `modQueue`, `memberDrawer`, the `newevent` / `saveevent` / `modq` actions, and the `members`, `activity`, `events` sample data in `troublecouple-hub-design/app.js`

## Global Constraints

- **Display role** (database.md §3.5) is derived, never stored:
  - order: **Banned** overrides everything, then Moderator > VIP > Subscriber > Follower
  - a Discord-only member (not linked, not on Twitch) shows **Discord**
  - role filter values are `all`, `mod`, `vip`, `sub`, `follower`, `banned` (prototype segments All, Mods, VIPs, Subs, Followers, Banned). `all` includes Discord-only members.
- **Members table** (prototype `memberRows`):
  - columns: Member, Role, Since (`followed_at`, else `joined_discord_at`, shown "Mon yyyy"), Watch hours (`watch_minutes_estimate / 60`, rounded), Last seen ("Online", "12m ago", "2h ago", "3d ago", or a date)
  - sort `last_seen_at desc`, then name
  - page size 25
  - search matches twitch_login, display name and discord_username, case-insensitive
  - empty state "No members found" / `Nobody called "{q}" in this group. Check the spelling or switch to All.`
- **Watch hours (D7b):** +5 minutes per chatter-list sample while live. The tooltip reads "Watch hours (est.)".
- **Privacy (D17):**
  - chat text is never stored
  - `moderation_queue_items.message_text` is set to an empty string 30 days after `resolved_at` (daily job)
  - notes are team-only, 1–500 characters
- **AutoMod hold expiry:** Twitch drops a hold after about 5 minutes. A pending item older than **5 minutes** becomes `expired` (job, and on read). Allow or Deny on an expired item answers 409 "This message expired on Twitch. Twitch only holds messages for a few minutes.".
- **Deny** = Twitch AutoMod DENY + a **600-second** timeout with reason "Held by AutoMod: {reason}" (prototype toast "{name} was timed out for 10 minutes.").
- **Timeout** default `durationSec: 600`, allowed 1–1,209,600 (Twitch's maximum of 2 weeks). **Ban** needs a reason of 1–200 characters ("Give a reason for the ban"). **Unban** has no reason.
- **Discord half of an action** (only when linked and Discord is connected):
  - VIP → add or remove the role whose plain name is `vip`
  - Timeout → `communication_disabled_until`
  - Ban / unban → `PUT` / `DELETE /guilds/{id}/bans/{user}`

  It goes through the outbox, so a Discord failure never undoes or blocks the Twitch action. Toasts follow the prototype: "{name} is now a VIP | They get the VIP badge on Twitch and the VIP role on Discord." and "{name} timed out for 10 minutes | Applied on Twitch and Discord." When the member is not linked, the second sentence becomes "Applied on Twitch."
- **Linking (D7):** manual only. `POST /api/members/{id}/link { discordMemberId }` merges a Discord-only row into a Twitch row (`link_source = manual`). `DELETE /api/members/{id}/link` splits it again. A Discord member can only be linked once; otherwise 409 "This Discord account is already linked to {name}.".
- **Activity feed** types: `follow`, `subscribe`, `resubscribe`, `gift_subs`, `raid`, `discord_join`, each deduped on `source_event_id`. Texts follow the prototype `activity` items:
  - "**{name}** followed"
  - "**{name}** subscribed (Tier 1)"
  - "**{name}** resubscribed for {n} months"
  - "**{name}** gifted {n} subs"
  - "**{name}** raided with {n} viewers"
  - "**{name}** joined the Discord"
- **KPIs** (prototype labels):
  - Followers: total, with "+N this month" (follow events this month)
  - Active chatters (30d): members with a chat message in the last 30 days, with "+N new this month" (`first_chat_at` this month)
  - Subscribers: current count, with "+N this month" (subscribe events this month)
  - Discord members: from `discord_guild`, with "+N this week" (`discord_daily_stats` joins). It shows "Not connected" while Discord is not connected.
- **Moderation tiles:** Timeouts, Bans, AutoMod holds over the last 7 days. The holds count Twitch queue items plus Discord AutoMod blocks (`discord_daily_stats.automod_blocks`).
- **Community events:**
  - name 1–80 ("Name the event")
  - type `discord_event` | `stream_event` | `gaming_session` (shown "Discord event" / "Stream event" / "Gaming session")
  - date and time in workspace time, in the future ("Pick a time in the future")
  - a Discord event also queues `discord.event.create`: `POST /guilds/{id}/scheduled-events`, entity_type 3 (external), location "TroubleCouple Hub", `scheduled_end_time` = start + 2 h, privacy 2
  - toast "Event created | {name} · {Sat 16 Dec} at {20:30}"
- **Copy and visuals** follow the prototype. Added elements carry `data-added`.
- **New dependencies:** none.

## Review Focus

1. **The same AutoMod hold arrives twice** (EventSub redelivery or reconnect), or Allow is clicked twice. Expected: one queue item; the second click answers with the current state and never calls Twitch twice. *Test in Task 4:* `Allowing_twice_calls_twitch_once`.
2. **Twitch refuses a member action** (the user is a moderator, already banned, or the token lacks rights). Expected: 409 with Twitch's reason in a sentence; `moderation_actions` records `failed`; the member's role does not change in the hub. *Test in Task 6:* `A_refused_ban_is_logged_and_changes_nothing`.
3. **A follower renames on Twitch** (login changes). Expected: the same member row (keyed on `twitch_user_id`) gets the new name; there is never a second row. *Test in Task 3:* `A_renamed_follower_keeps_one_row`.
4. **A search or a hand-edited URL with an unknown role, page 0 or page 999.** Expected: the defaults for an unknown role, page clamped to 1..last, never a 500. *Test in Task 5:* `Unknown_filters_fall_back_and_pages_are_clamped`.
5. **Linking a Discord member who is already linked elsewhere, or unlinking a member that came from Discord only.** Expected: 409 with the sentence from Global Constraints; unlink of a never-linked row → 409 "This member is not linked."; no rows are lost. *Test in Task 6:* `Linking_twice_is_refused_and_unlinking_restores_two_rows`.

---

### Task 1: Schema and domain

**Files:**
- Create in `server/src/TroubleCouple.Domain/Community/`: `CommunityMember.cs`, `MemberNote.cs`, `ModerationQueueItem.cs`, `ModerationAction.cs`, `ActivityEvent.cs`, `CommunityEvent.cs`, `MemberRoles.cs`
- Create: `server/src/TroubleCouple.Infrastructure/Persistence/Configurations/CommunityConfiguration.cs`, and migration `Community` (with a `pg_trgm` GIN index on `twitch_login` and `discord_username`)
- Modify: `IAppDbContext`, `AppDbContext`
- Test: `server/tests/TroubleCouple.Domain.Tests/Community/CommunityMemberTests.cs`, `CommunityEventTests.cs`, `ModerationQueueItemTests.cs`

**Interfaces:**
- Produces:
  - `CommunityMember` (columns per database.md §3.5, plus `first_chat_at timestamptz null`):
    - `FromTwitch(twitchUserId, login, displayName, now)`, `FromDiscord(discordUserId, username, joinedAt, now)`
    - `ApplyTwitch(login, displayName)`, `SetFollowed(DateTimeOffset?)`, `SetSubscription(bool, string? tier, int months)`
    - `SetVip(bool)`, `SetModerator(bool)`, `SetBanned(bool, DateTimeOffset? at)`
    - `RecordChat(int messages, DateTimeOffset at)` (sets `first_chat_at` once), `AddWatchMinutes(int)`, `Seen(DateTimeOffset)`
    - `LinkDiscord(CommunityMember discordOnly, string source)`: copies the Discord fields; the caller deletes the other row
    - `UnlinkDiscord() → CommunityMember` (a new Discord-only row)
    - `string DisplayRole` (`banned`, `mod`, `vip`, `sub`, `follower`, `discord`)
    - `string Name` (display name, else login, else discord_username)
  - `MemberNote.Create(memberId, authorUserId, body, now)`: body 1–500 trimmed; otherwise `DomainValidationException("body", "Write a note first")` / "Keep notes under 500 characters".
  - `ModerationQueueItem.Hold(externalMessageId, memberId?, authorName, text, reason, heldAt)`:
    - `Resolve(string status, Guid? userId, DateTimeOffset now)` with `allowed`, `denied` or `expired`
    - `bool IsExpired(DateTimeOffset now)` (pending and older than 5 minutes)
    - `PurgeText()`
  - `ModerationAction.Record(memberId, platform, action, durationSec?, reason?, userId?, now, result, error?)`
  - `ActivityEvent.Create(type, memberId?, actorName, dataJson, occurredAt, sourceEventId)`
  - `CommunityEvent.Create(name, type, startsAt, userId, now)` with name 1–80 ("Name the event"), a future time ("Pick a time in the future") and `SetDiscordEventId(string)`
  - Constants classes: `ActivityTypes`, `ModerationActions`, `QueueStatuses`, `CommunityEventTypes`

- [ ] **Step 1:** Write the failing tests:
  - `Banned_overrides_every_other_role` (mod + banned → `banned`)
  - `Role_order_is_mod_vip_sub_follower`
  - `A_discord_only_member_shows_discord`
  - `First_chat_is_remembered_once`
  - `Linking_copies_discord_and_unlinking_gives_it_back`
  - `A_hold_expires_after_five_minutes`
  - `Resolving_twice_keeps_the_first_result` (second `Resolve` → `InvalidOperationException`)
  - `Notes_are_one_to_500_characters`
  - `Events_need_a_name_and_a_future_time`
- [ ] **Step 2:** Run `dotnet test server/tests/TroubleCouple.Domain.Tests --filter Community`. Expected: FAIL (types missing).
- [ ] **Step 3:** Implement the entities, the configurations and the migration (dummy env vars as before).
- [ ] **Step 4:** Run the domain tests, then the integration suite. Expected: PASS.
- [ ] **Step 5:** Commit `feat(domain): community members, notes, AutoMod queue, moderation actions, activity and events`.

### Task 2: Twitch and Discord clients for the community

**Files:**
- Modify: `ITwitchApi.cs`, `TwitchApi.cs`, `IDiscordApi.cs`, `DiscordApi.cs`
- Test: `server/tests/TroubleCouple.Integrations.Tests/Twitch/TwitchCommunityApiTests.cs`, `.../Discord/DiscordMembersApiTests.cs`

**Interfaces:**
- Produces (Helix, broadcaster token, the broadcaster as moderator):
  - Records:
    - `TwitchFollower(UserId, Login, Name, FollowedAt)`
    - `TwitchSubscriber(UserId, Login, Name, Tier)`
    - `TwitchUserRef(UserId, Login, Name)`
    - `TwitchBan(UserId, Login, Name, CreatedAt, ExpiresAt?)`
  - Reads, all following the cursor:
    - `GetFollowersAsync()` (`channels/followers`)
    - `GetSubscribersAsync()` (`subscriptions`)
    - `GetVipsAsync()` (`channels/vips`)
    - `GetModeratorsAsync()` (`moderation/moderators`)
    - `GetBannedAsync()` (`moderation/banned`, timeouts excluded: `expires_at` empty)
    - `GetChattersAsync()` (`chat/chatters`, `moderator_id` = broadcaster)
  - Writes:
    - `ResolveAutoModAsync(string msgId, bool allow)` (`POST moderation/automod/message`, `action` ALLOW/DENY)
    - `BanAsync(userId, int? durationSec, string reason)` (`POST moderation/bans`; a duration makes it a timeout)
    - `UnbanAsync(userId)`
    - `AddVipAsync(userId)`, `RemoveVipAsync(userId)`
  - Errors: a 400/409/422 from Twitch → `TwitchApiException` carrying Twitch's `message` (Review Focus 2).
- Produces (Discord, bot token):
  - `DiscordMemberInfo(UserId, Username, DisplayName, JoinedAt, IsBot)`
  - `GetMembersAsync(guildId)` (`GET /guilds/{id}/members?limit=1000&after=`, all pages, bots left out)
  - `TimeoutMemberAsync(guildId, userId, DateTimeOffset? until)`
  - `BanMemberAsync(guildId, userId, reason)`, `UnbanMemberAsync`
  - `AddMemberRoleAsync(guildId, userId, roleId)`, `RemoveMemberRoleAsync`
  - `CreateScheduledEventAsync(guildId, name, start, end, location) → id`

- [ ] **Step 1:** Write the failing tests:
  - `Followers_follow_the_cursor`
  - `Banned_list_leaves_out_timeouts`
  - `A_timeout_is_a_ban_with_a_duration`
  - `AutoMod_allow_sends_the_moderator_and_message`
  - `Twitch_refusals_carry_twitchs_message`
  - `Discord_members_page_with_after_and_skip_bots`
  - `Scheduled_event_is_external_with_an_end_time`
- [ ] **Step 2:** Run. Expected: FAIL.
- [ ] **Step 3:** Implement following the existing client patterns.
- [ ] **Step 4:** Run. Expected: PASS.
- [ ] **Step 5:** Commit `feat(twitch,discord): community reads and moderation writes`.

### Task 3: Member sync, EventSub ingestion and the activity feed

**Files:**
- Create: `server/src/TroubleCouple.Application/Community/CommunitySyncService.cs`, `CommunityEventIngest.cs` (EventSub → members and activity), `ChatterSampler.cs`
- Create: `server/src/TroubleCouple.Infrastructure/Jobs/CommunityJobs.cs` (sync every 15 minutes and at start; chatters every 5 minutes while live; daily purge and expiry)
- Modify:
  - `TwitchEventSubService`: subscribe and dispatch `channel.follow` (already subscribed), `channel.subscribe`, `channel.subscription.message`, `channel.subscription.gift`, `channel.raid` (to the broadcaster), `channel.vip.add/remove`, `channel.moderator.add/remove`, `automod.message.hold/update` (v2)
  - `LiveTracker` chat: per-user counts flushed every minute
  - `DiscordEventHandler`: `MemberJoined` → member + `discord_join` activity
  - `ILiveNotifier` + hub: `CommunityChangedAsync`
- Test: `server/tests/TroubleCouple.Api.IntegrationTests/Community/CommunitySyncTests.cs`, `CommunityIngestTests.cs`

**Interfaces:**
- Consumes: Task 1 entities, Task 2 clients.
- Produces:
  - `CommunitySyncService.SyncAsync(ct) → CommunitySyncResult(Added, Updated)`:
    - upserts by `twitch_user_id` / `discord_user_id`
    - clears the VIP, mod, sub and banned flags of people no longer in those lists
    - a follower missing from the list keeps their row but gets `followed_at = null`
  - `CommunityEventIngest.HandleAsync(string subscriptionType, JsonElement e, string messageId, ct)`
  - `ChatterSampler.SampleAsync(ct)`: +5 watch minutes per chatter, creating members for chatters not seen before
  - `CommunityChatCounter` (singleton): `Add(userId, login, name, at)` / `Flush`
  - SignalR `communityChanged`, sent after a sync that changed something, after each activity event and after each queue change

- [ ] **Step 1:** Write the failing tests:
  - `Sync_builds_members_from_followers_subs_vips_mods_and_bans`
  - `Sync_clears_roles_that_were_taken_away`
  - `A_renamed_follower_keeps_one_row`
  - `Discord_members_are_added_as_discord_only`
  - `A_follow_event_creates_a_member_and_one_activity_even_when_delivered_twice`
  - `A_resub_records_the_months`
  - `A_gift_records_the_count`
  - `An_incoming_raid_records_the_viewers`
  - `Chat_messages_count_per_member_without_text`
  - `Chatter_samples_add_five_minutes`
  - `A_discord_join_is_activity`
  - `The_welcome_subscribes_to_the_community_events` (updates the EventSub types assertion)
- [ ] **Step 2:** Run. Expected: FAIL.
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** Run. Expected: PASS.
- [ ] **Step 5:** Commit `feat(community): members from Twitch and Discord, live ingestion, chatter watch time, activity feed`.

### Task 4: AutoMod review queue

**Files:**
- Create: `server/src/TroubleCouple.Application/Community/ModerationQueueService.cs`, `server/src/TroubleCouple.Api/Controllers/ModerationController.cs`
- Test: `server/tests/TroubleCouple.Api.IntegrationTests/Community/ModerationQueueTests.cs`

**Interfaces:**
- Produces:
  - `GET /api/moderation/queue` → `[{ id, author, text, reason, heldAt, memberId }]` (pending only, oldest first; expired ones are marked on read)
  - `GET /api/moderation/queue/count` → `{ count }` (nav badge)
  - `POST /api/moderation/queue/{id}/allow` → 200 `{ status: "allowed" }`
  - `POST /api/moderation/queue/{id}/deny` → 200 `{ status: "denied" }`; also a 600-second timeout and a `moderation_actions` row (`message_deny`)
  - Already resolved → 200 with the current status, without calling Twitch. Expired → 409 with the Global Constraints sentence. A Twitch 400 "invalid msg_id" → the item becomes expired, then 409.
  - The `automod.message.hold` ingest creates the item (deduped on the message id). `automod.message.update` resolves it with the status Twitch reports (approved/denied/expired), resolved by null = elsewhere.
  - Daily purge of the text 30 days after resolution.

- [ ] **Step 1:** Write the failing tests:
  - `A_hold_appears_in_the_queue_once`
  - `Allowing_releases_the_message_on_twitch` (exit criterion: the body `{ user_id: broadcaster, msg_id, action: "ALLOW" }`)
  - `Denying_also_times_the_author_out_for_ten_minutes`
  - `Allowing_twice_calls_twitch_once`
  - `An_expired_hold_explains_itself`
  - `A_decision_made_on_twitch_resolves_the_item`
  - `Text_is_purged_thirty_days_after_resolution`
  - `The_queue_count_feeds_the_badge`
- [ ] **Step 2:** Run. Expected: FAIL.
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** Run. Expected: PASS.
- [ ] **Step 5:** Commit `feat(community): AutoMod review queue with allow, deny and expiry (D11, D17)`.

### Task 5: Members API, drawer data, notes and CSV export

**Files:**
- Create: `server/src/TroubleCouple.Application/Community/MemberService.cs`, `server/src/TroubleCouple.Api/Controllers/MembersController.cs`
- Test: `server/tests/TroubleCouple.Api.IntegrationTests/Community/MembersEndpointsTests.cs`

**Interfaces:**
- Produces:
  - `GET /api/members?q=&role=&page=` → `{ items: [{ id, name, role, since, watchHours, chatMessages, lastSeenAt, online, discord }], page, totalPages, total, counts: { all, mod, vip, sub, follower, banned } }`. `online` = seen in chat within the last 10 minutes while live.
  - `GET /api/members/{id}` → `{ …row, subMonths, twitchLogin, discordUsername, linked, activity: [{ type, text, at }], notes: [{ id, author, body, at }] }`. Activity is the member's last 10 `activity_events` plus clips they created (`clips.creator_name` = login) as "Created a clip: {title}".
  - `POST /api/members/{id}/notes` `{ body }` → 201 note
  - `GET /api/members/export` → `text/csv`, `members.csv` with columns `Name,Role,Since,Watch hours,Chat messages,Last seen,Twitch,Discord`, all members matching `q`/`role`, RFC 4180 quoting

- [ ] **Step 1:** Write the failing tests:
  - `Members_are_listed_by_last_seen_with_role_counts`
  - `Role_filter_and_search_combine`
  - `Unknown_filters_fall_back_and_pages_are_clamped`
  - `The_drawer_shows_activity_clips_and_notes`
  - `Notes_are_saved_with_their_author`
  - `Export_is_csv_with_quoting` (a name with a comma and a quote)
- [ ] **Step 2:** Run. Expected: FAIL.
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** Run. Expected: PASS.
- [ ] **Step 5:** Commit `feat(community): members list, drawer data, private notes and CSV export`.

### Task 6: Member actions and linking

**Files:**
- Create: `server/src/TroubleCouple.Application/Community/MemberActionService.cs`, `DiscordMemberActionHandler.cs` (`discord.member.action`)
- Modify: `MembersController`
- Test: `server/tests/TroubleCouple.Api.IntegrationTests/Community/MemberActionsTests.cs`

**Interfaces:**
- Produces:
  - `POST /api/members/{id}/vip` / `DELETE` (policy `community.vip`)
  - `POST /api/members/{id}/timeout` `{ durationSec?, reason? }`
  - `POST /api/members/{id}/ban` `{ reason }` / `DELETE /api/members/{id}/ban` (policy `community.ban`)
  - All of them → 200 `{ member, discord: bool }`. `discord` = a Discord half was queued; the web uses it to pick the toast's second sentence.
  - Twitch success → flags updated, a `moderation_actions` row with `succeeded`, a Discord outbox message when linked. Twitch refusal → 409 "Twitch refused: {message}", a `failed` row, nothing else changed.
  - A Discord-only member: VIP, timeout and ban act on Discord only (outbox), and the answer says so.
  - `POST /api/members/{id}/link` `{ discordMemberId }`, `DELETE /api/members/{id}/link`, with the Global Constraints sentences.
  - `GET /api/members/discord?q=` → Discord-only members to pick from (link picker).

- [ ] **Step 1:** Write the failing tests:
  - `Giving_vip_calls_twitch_and_queues_the_discord_role_when_linked`
  - `A_timeout_defaults_to_ten_minutes`
  - `A_ban_needs_a_reason`
  - `A_refused_ban_is_logged_and_changes_nothing`
  - `Unban_clears_the_banned_role`
  - `Linking_twice_is_refused_and_unlinking_restores_two_rows`
  - `Actions_on_a_discord_only_member_go_to_discord`
- [ ] **Step 2:** Run. Expected: FAIL.
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** Run. Expected: PASS.
- [ ] **Step 5:** Commit `feat(community): VIP, timeout, ban and unban on Twitch and linked Discord; manual linking (D7)`.

### Task 7: Community summary, moderation tiles, activity and events API

**Files:**
- Create: `server/src/TroubleCouple.Application/Community/CommunitySummaryService.cs`, `CommunityEventService.cs`, `DiscordScheduledEventHandler.cs` (`discord.event.create`)
- Create: `server/src/TroubleCouple.Api/Controllers/CommunityController.cs` (`api/community/summary`, `api/activity`) and `EventsController.cs`
- Test: `server/tests/TroubleCouple.Api.IntegrationTests/Community/CommunitySummaryTests.cs`, `CommunityEventsTests.cs`

**Interfaces:**
- Produces:
  - `GET /api/community/summary` → `{ followers: { total, thisMonth }, activeChatters: { total, newThisMonth }, subscribers: { total, thisMonth }, discord: { connected, members, thisWeek } }`
  - `GET /api/moderation/summary?days=7` → `{ timeouts, bans, automodHolds }`
  - `GET /api/activity?limit=10` (max 50) → `[{ id, type, text, at }]`, newest first, texts per Global Constraints
  - `GET /api/events?from=` → upcoming `[{ id, name, type, startsAt, discordEventId }]` (from = now by default)
  - `POST /api/events` `{ name, type, date, time }` → 201. A Discord event queues `discord.event.create`; the handler stores the event id.

- [ ] **Step 1:** Write the failing tests:
  - `Kpis_count_this_month_and_this_week`
  - `Active_chatters_count_the_last_thirty_days`
  - `Moderation_tiles_add_discord_automod_blocks`
  - `Activity_reads_like_the_prototype`
  - `Creating_a_discord_event_creates_it_on_discord`
  - `An_event_in_the_past_is_refused`
  - `Upcoming_events_are_ordered`
- [ ] **Step 2:** Run. Expected: FAIL.
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** Run. Expected: PASS.
- [ ] **Step 5:** Commit `feat(community): KPIs, moderation tiles, activity feed and community events with Discord scheduled events`.

### Task 8: Community page

**Files:**
- Create in `web/src/features/community/`: `api.ts`, `CommunityPage.tsx`, `MembersCard.tsx`, `ModerationCard.tsx`, `ActivityCard.tsx`, `EventsCard.tsx`
- Modify:
  - `router.tsx` (`/community`)
  - `lib/realtime.ts` (`communityChanged` → invalidate `["community"]`)
  - `Sidebar.tsx` (Community badge = queue count, aria-label "{n} held messages to review")
  - the Overview "Held messages" quick action badge
- Test: `web/src/features/community/CommunityPage.test.tsx`

**Interfaces:**
- Produces the prototype `P.community` layout:
  - header text and buttons "Export list" (downloads `/api/members/export` with the current filters) and "Create event"
  - 4 KPI tiles
  - Members card: search, role segments, table, pagination (`data-added` when there is more than one page)
  - Moderation card: 3 tiles, "Held for review" with its count, queue rows with Allow / Deny icon buttons ("Allow message" / "Deny message"), and "Queue is clear" when empty
  - Recent activity with a "Live feed" badge
  - Community events cards
  - Filters live in the URL (`?q=&role=&page=`)
  - Allow / Deny toasts: "Message allowed | {name}'s message is now visible in chat." / "Message denied | {name} was timed out for 10 minutes."

- [ ] **Step 1:** Write the failing tests:
  - `filters live in the URL and the table follows them`
  - `allowing a held message removes it and says so`
  - `an expired hold shows why`
  - `the queue shows clear when empty`
  - `export downloads the current filter`
  - `the nav badge counts held messages`
  - `a communityChanged message refreshes the page`
- [ ] **Step 2:** Run `npx vitest run src/features/community`. Expected: FAIL.
- [ ] **Step 3:** Implement with the prototype's classes.
- [ ] **Step 4:** Run. Expected: PASS. `tsc` and lint are clean.
- [ ] **Step 5:** Commit `feat(web): Community page with members, moderation queue, activity and events`.

### Task 9: Member drawer, event modal, Overview events

**Files:**
- Create: `web/src/features/community/MemberDrawer.tsx`, `BanDialog.tsx`, `LinkDiscordDialog.tsx`, `CreateEventModal.tsx`
- Modify: `OverviewPage.tsx` (Upcoming community events, top 4), the `TopBar` Create menu (a "Create community event" item, `data-added`)
- Test: `web/src/features/community/MemberDrawer.test.tsx`, `CreateEventModal.test.tsx`, plus the Overview test

**Interfaces:**
- Produces the prototype `memberDrawer`:
  - name, role badge, "{n} months subbed"
  - 4 stat tiles: Watch hours, Chat messages, Following since, Last seen
  - recent activity and notes (the list plus the "Private mod note" field, saved on blur or Enter)
  - footer: Give VIP / Remove VIP, Timeout, Ban / Unban
  - Ban opens `BanDialog` (reason required, "Ban {name}?")
  - "Link Discord" / "Unlink Discord" (`data-added`) with a searchable picker
  - Escape and the overlay close it, and focus goes back to the row
- Produces the prototype `newevent` modal: Event name / Type / Date / Time, "Name the event", the past-time error, and the Global Constraints toast.

- [ ] **Step 1:** Write the failing tests:
  - `the drawer shows the member's stats activity and notes`
  - `a note is saved`
  - `ban needs a reason and confirms`
  - `timeout says where it was applied` ("Applied on Twitch." when not linked)
  - `linking picks a discord member`
  - `create event validates and announces itself`
  - `overview lists the next four community events`
- [ ] **Step 2:** Run. Expected: FAIL.
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** Run the full web suite. Expected: PASS.
- [ ] **Step 5:** Commit `feat(web): member drawer with notes, VIP, timeout, ban and linking; community events modal; Overview events`.

### Task 10: Visual comparison, docs, exit

**Files:**
- Create: `web/e2e/community-fixture.ts` (the prototype `members`, `activity`, `events`, `S.mq`, and the KPI values)
- Modify: `web/e2e/visual.spec.ts` (Community at 1440 / 900 / 390; hide relative times, avatars' presence dots, `[data-added]`)
- Modify docs:
  - `api.md` §8: the actual DTOs, the new count/discord/link endpoints, reason codes
  - `database.md` §3.5: `first_chat_at`
  - `integrations.md` §1.3: what is subscribed
  - `README.md`: "Community and moderation"
  - `development-roadmap.md`: Phase 8 status
  - `adr/014-community-and-moderation.md`: direct Twitch calls for AutoMod and member actions vs the outbox for Discord; members keyed per platform; no chat text
- [ ] **Step 1:** Run `npx playwright test`. Expected: the new comparisons FAIL until the page matches; fix until they PASS at 2 %.
- [ ] **Step 2:** Run the whole verification: `dotnet format --verify-no-changes`, `dotnet test`, `npx vitest run`, `npx tsc -b`, `npm run lint`, `npx playwright test`. Expected: all PASS.
- [ ] **Step 3:** Commit `docs: community phase (ADR-014); visual comparison for the Community page`.
- [ ] **Step 4 (owner):** The exit check:
  1. In Twitch chat, send a message that AutoMod holds (for example from a second account).
  2. It appears in the hub's queue within seconds.
  3. Allow it → it appears in chat.
  4. Hold another one, Deny it → it stays hidden and the author is timed out for 10 minutes.
