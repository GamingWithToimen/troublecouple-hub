# Phase 9: Gaming sessions, implementation plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** the team plans gaming sessions with the community. A community member joins from the Discord post and appears in the hub at once; team members join in the hub. A full session has a waitlist that promotes itself.

**Architecture:**
- **Domain owns capacity.** `GamingSession.Join` / `Leave` decide joined vs waitlisted and promote the first waitlisted player. The service calls them inside a transaction that locks the session row (`SELECT … FOR UPDATE`, database.md §3.6), so two simultaneous joins cannot overfill it.
- **Two kinds of players.** A participant is either a community member (Discord button, D15) or a hub user (team member joining in the hub). The channel's own account is never a community member (Phase 8 ruling), so team members are stored by `user_id` instead.
- **Discord through the outbox:**
  - `discord.session.post`: create the post, edit it on every change, mark it cancelled
  - `discord.session.dm`: waitlist promotion
  - `discord.session.reminder`: 30 minutes before start
- **Buttons through the gateway.** A Join / Leave click arrives on the gateway (`INTERACTION_CREATE`). It is answered directly over REST within 3 s with an ephemeral message, because the outbox would be too slow for Discord's 3-second limit.
- **Realtime.** A new `sessionsChanged` SignalR message refreshes the page, the calendar and the Overview.

**Tech Stack:** existing. No new dependencies. No new Discord permissions: Send Messages covers posts, and DMs and interaction answers need none.

**Spec:**
- `docs/development-roadmap.md` Phase 9
- `docs/api.md` §10
- `docs/database.md` §3.6
- `docs/integrations.md` §2.5 (gaming sessions row)
- decisions D12 (edit, cancel, result and MVP), D15 (who joins, and how), D16 (Undo pattern)
- `docs/open-decisions.md` §0 (posts in #looking-for-group)
- `docs/design-analysis.md` (`/sessions`)
- prototype `troublecouple-hub-design/app.js`: `P.sessions`, `gCard`, `joinBtn`, `sStat`, `sessionForm`, `saveSession`, `sessionModal`, `joinSession`, the `sessions` / `pastSessions` sample data, and the calendar's `.ev.sess`

## Global Constraints

- **Status:**
  - stored: `scheduled`, `cancelled`, `completed`
  - shown (prototype `sStat`): **Full** when joined ≥ max, else **Starting soon** when it starts within 12 hours, else **Open**
  - a session is **past** once `starts_at` < now and it is not cancelled. Saving a result sets `completed`.
- **Validation** (prototype `saveSession`, database.md §3.6):
  - title 1–80, "Add a title for the session"
  - start in the future, "Pick a future date"
  - max players 2–32, default 4
  - notes ≤ 500
  - platform: `pc` PC, `cross_play` Cross-play, `playstation` PlayStation, `xbox` Xbox, `switch` Switch, `browser` Browser
  - audience: `everyone` Everyone, `discord_members` Discord members, `subscribers` Subscribers, `vips_and_mods` VIPs and mods
  - voice channel: a voice channel from `discord_channels`, or none when Discord is not connected
- **Join rules:**
  - joining when joined < max → `joined`; otherwise `waitlisted` with the next position (1-based)
  - joining twice is a no-op that returns the current state
  - leaving promotes waitlist position 1 to `joined` and renumbers the rest
  - leaving when not in → no-op
  - a cancelled session refuses with 409 "This session was cancelled."
  - a started session refuses with 409 "This session already started."
  - editing max players below the current joined count refuses with 400 `maxPlayers` "{n} players already joined. Keep at least {n} slots."
- **Who can join (D15):**
  - hub team members always may join
  - on Discord: `everyone` and `discord_members` = anyone in the server
  - `subscribers` = has a role whose plain name contains `subscriber`
  - `vips_and_mods` = has a role whose plain name is `vip` or contains `mod`
  - Role names are read from `discord_roles` (`DiscordRefreshService.Plain`), never hard-coded IDs.
- **Discord post** in the session channel (`DiscordNotificationSettings.SessionChannelId`, default the channel whose plain name is `looking-for-group`):
  - embed title `{title}`
  - description `{game} · {Ddd d Mmm} at {HH:mm} · {Platform}`, a line `Voice: #{voice}` when set, then the notes, then `**{joined}/{max} players**` plus ` · {n} waiting` when there is a waitlist
  - buttons `Join` (primary, custom id `session:{id}:join`) and `Leave` (secondary, `session:{id}:leave`)
  - a cancelled post gets the title prefix `Cancelled: ` and no buttons
  - no mentions (`allowed_mentions` empty)
- **Interaction answers** (ephemeral, within 3 s):
  - "You're in. See you at {HH:mm}!"
  - "Added to the waitlist, number {n}. We'll DM you if a slot opens."
  - "You're already in." / "You're already on the waitlist, number {n}."
  - "You left the session." / "You weren't in this session."
  - "This session is for subscribers." / "This session is for VIPs and mods."
  - "This session was cancelled." / "This session already started."
- **Promotion DM:** "A slot opened in **{title}** ({Ddd d Mmm} at {HH:mm}). You're in!" A DM that fails (closed DMs, 50007) is logged in the outbox and not retried (integrations.md).
- **Reminder:**
  - when: 30 minutes before start (`reminder_sent_at` set once)
  - what: one message in the session channel, replying to the post: "Starting in 30 minutes: **{title}**. {mentions of joined Discord players}"
  - `allowed_mentions.users` = exactly those players
  - not sent for a cancelled session
- **Web copy (prototype):**
  - page: "Play with your community. Sessions show up in Discord and players get a reminder 30 minutes before start."
  - tabs: Upcoming / Joined by me / Past sessions, with counts
  - empty mine: "You have not joined any sessions yet" / "Pick a session from Upcoming, or schedule your own and invite the Clubhouse." / "Browse sessions"
  - toasts:
    - "You joined the session | {game} · {Today|Tomorrow|Ddd d Mmm} at {HH:mm}. Reminder 30 minutes before start." with Undo
    - "Added to the waitlist | You are number {n} for {title}. We will DM you on Discord if a slot opens."
    - "You left the session | {title}" with Undo
    - "Session scheduled | {game} · {fd} at {ft} · posted in #{channel}"; without Discord: "· Discord is not connected"
  - the form description says "The session is posted in #{channel}." (the prototype's #game-night became #looking-for-group, open-decisions §0)
- **Calendar:** `GET /api/streams` fills `sessions` with `{ id, title, game, startsAt }` for scheduled and completed sessions in range. They render as `.ev.sess` links to `/sessions?session={id}`.
- **Community events:** creating a session also creates a `community_events` row with type `gaming_session` and `gaming_session_id`. Editing keeps its name and time in step; cancelling deletes it. So the Overview and Community pages show sessions without extra code.

## Review Focus

1. **Two people take the last slot at the same moment** (a hub click and a Discord button). Expected: one `joined`, the other `waitlisted` number 1; never max + 1 joined. *Test in Task 3:* `Two_joins_for_the_last_slot_fill_it_once`.
2. **A player leaves a full session with a waitlist.** Expected: number 1 is promoted, the others move up, exactly one promotion DM is queued, and the post shows the new count. Leaving twice changes nothing. *Test in Task 1:* `Leaving_promotes_the_first_waitlisted_and_renumbers`. *Test in Task 4:* `A_promotion_queues_one_dm_and_a_post_edit`.
3. **A stale Discord button on a cancelled or already started session.** Expected: the ephemeral refusal sentence, no participant change, no error in the log. *Test in Task 4:* `Buttons_on_a_cancelled_or_started_session_answer_and_change_nothing`.
4. **Editing max players below the joined count, or an edit racing another edit.** Expected: 400 with the Global Constraints sentence; a stale `If-Match` answers 412, as streams do. *Test in Task 3:* `Max_players_cannot_drop_below_joined_and_stale_edits_are_refused`.
5. **A Discord member without the required role clicks Join, or the same member clicks Join twice.** Expected: the role sentence and nothing stored; a second click answers "You're already in." and stores nothing new. *Test in Task 4:* `Audience_is_enforced_from_discord_roles_and_double_clicks_are_idempotent`.

---

### Task 0: Phase 8 follow-ups (the review's deferred minors, owner request 30 Nov 2026)

**Files:** in `server/src/TroubleCouple.Application/Community/`, `Discord/`, `Infrastructure/Jobs/DiscordJobs.cs`, `web/src/features/community/`, `web/src/features/discord/DiscordPage.tsx`, `web/src/components/layout/Sidebar.tsx`, `features/overview/OverviewPage.tsx`, with tests next to the existing Phase 8 tests.

Each fix gets a test that fails first:

1. **Discord name.** A Discord join stores the username, the same value the sync stores. `MemberJoined` gains `Username`, and `Name` stays the display name for the activity text. *Test:* `A_join_and_the_sync_store_the_same_discord_username`.
2. **Recount.** The recount restores the pending live counts when it fails for any reason (try/finally), and does not count gateway messages stamped before the cutoff twice: it only takes counts stamped before the cutoff. *Tests:* `A_failed_recount_keeps_the_live_counts`, `Messages_seen_during_a_recount_are_counted_once`.
3. **Restart bot.** "Restart bot" returns as soon as the gateway is up. The 14-day recount runs afterwards, outside the gate, on the service's stopping token. `RefreshNowAsync` is removed if it has no callers. *Test:* `Restart_returns_before_the_history_recount_finishes`.
4. **Atomic link and unlink.** Link and unlink run in one database transaction. *Test:* `A_failing_link_leaves_both_rows_untouched`.
5. **Stale link picker.** A Discord member who was merged away answers 409 "This Discord account is already linked to {name}.". The request may carry `discordUserId`, which is looked up when the row id is gone. *Test:* `Linking_a_merged_discord_row_names_who_has_it`.
6. **Expired holds.** Queue rows older than 5 minutes are hidden client-side. The queue and the count refetch every 30 s while items are pending. *Test (web):* `an expired hold disappears without a reload`.
7. **Empty segment copy.** With no search, an empty segment says "No {segment} yet" / "People show up here as they follow, subscribe or join the Discord." *Test (web):* `an empty segment without a search explains itself`.
8. **Guarded storage.** The Discord channel-order preference goes through a guarded storage helper (try/catch), like `usePreferences`. *Test (web):* `blocked storage falls back to most active`.
9. **Searchable index.** Member search uses `EF.Functions.ILike` with `%`, `_` and `\` escaped, so the trigram index applies. *Test:* the existing `Role_filter_and_search_combine` keeps passing, plus `A_percent_sign_is_searched_literally`.
10. **Note on Escape.** A typed note is saved when the drawer closes (Escape, overlay, X). *Test (web):* `a typed note is saved when the drawer closes`.
11. **Departed Discord members.** A Discord-only member who is no longer in the guild list after a successful member sync is marked `left_discord_at` (new nullable column). Such members are hidden from All and the link picker; a linked member only loses the Discord half. *Test:* `Discord_members_who_left_are_hidden`.
12. **Queue count permission.** `useQueueCount` runs only for users with `community.read`. *Test (web):* `a moderator without community does not ask for the queue count`.
13. **Sub months.** Unsubscribing resets `SubMonths` to 0. *Test:* `Unsubscribing_clears_sub_months`.

- [ ] **Step 1:** Write the failing tests above.
- [ ] **Step 2:** Run. Expected: FAIL.
- [ ] **Step 3:** Implement (migration `CommunityLeftDiscord`).
- [ ] **Step 4:** Run the server and web suites. Expected: PASS.
- [ ] **Step 5:** Commit `fix(community): phase 8 follow-ups (Discord name, recount, restart, atomic link, stale picker, expired holds, copy, storage, search index, note on close, departed members, queue count permission, sub months)`.

### Task 1: Schema and domain

**Files:**
- Create in `server/src/TroubleCouple.Domain/Sessions/`: `GamingSession.cs`, `SessionParticipant.cs`, `SessionValues.cs` (constants: `SessionStatuses`, `SessionPlatforms`, `SessionAudiences`, `ParticipantStatuses`, `ParticipantSources`)
- Create: `server/src/TroubleCouple.Infrastructure/Persistence/Configurations/SessionConfiguration.cs`, migration `Sessions`
- Modify:
  - `IAppDbContext` and `AppDbContext`: `GamingSessions`, `SessionParticipants`, `Task LockSessionAsync(Guid id, CancellationToken)`, which runs `SELECT 1 FROM gaming_sessions WHERE id = @id FOR UPDATE` and only works inside a transaction
  - `CommunityEvent`: add `GamingSessionId`
  - `DiscordNotificationSettings`: add `SessionChannelId`, filled by `FillChannels` with the plain name `looking-for-group` (`DiscordRefreshService.SessionChannel`) and editable in the existing notification settings
- Test: `server/tests/TroubleCouple.Domain.Tests/Sessions/GamingSessionTests.cs`

**Interfaces:**
- Produces:
  - `GamingSession`:
    - columns per database.md §3.6, plus `xmin` concurrency and a `Participants` collection
    - `static Create(Guid categoryId, string title, DateTimeOffset startsAt, string platform, int maxPlayers, Guid hostUserId, string? voiceChannelId, string audience, string? notes, DateTimeOffset now)`
    - `Edit(…same fields except host…, DateTimeOffset now)`
    - `Cancel()`
    - `SetResult(string? text, Guid? mvpParticipantId, DateTimeOffset now)`: only when past, MVP must be a joined participant, sets `completed`
    - `JoinResult Join(Guid? memberId, Guid? userId, string source, DateTimeOffset now)`
    - `LeaveResult Leave(Guid? memberId, Guid? userId, DateTimeOffset now)`
    - `string ShownStatus(DateTimeOffset now)`: `full` / `soon` / `open`
    - `bool IsPast(DateTimeOffset now)`
    - `int JoinedCount`, `int WaitingCount`
    - `SetDiscordMessage(string id)`, `MarkReminded(DateTimeOffset now)`
  - `record JoinResult(string Status, int? Position, bool Changed)`: `Status` is `joined` or `waitlisted`
  - `record LeaveResult(bool Changed, SessionParticipant? Promoted)`
  - `SessionParticipant`:
    - fields: `Id`, `SessionId`, `MemberId?`, `UserId?`, `Status`, `WaitlistPosition?`, `JoinedAt`, `Source`
    - check: exactly one of `MemberId` and `UserId`
    - unique (`session_id`, `member_id`) and (`session_id`, `user_id`) where not null
  - The errors in Global Constraints, as `DomainValidationException` (fields `title`, `startsAt`, `maxPlayers`, `platform`, `audience`, `notes`, `mvp`) or `ConflictException` (cancelled, started).

- [ ] **Step 1:** Write the failing domain tests:
  - `Joining_fills_slots_then_the_waitlist_in_order` (max 2: three joins → joined, joined, waitlisted 1)
  - `Joining_twice_changes_nothing`
  - `Leaving_promotes_the_first_waitlisted_and_renumbers` (waitlist 1, 2, 3 → after a leave: the old 1 is joined, then 1, 2; `Promoted` is the old 1)
  - `Leaving_from_the_waitlist_renumbers_without_promoting`
  - `Cancelled_and_started_sessions_refuse_join_and_leave`
  - `Shown_status_is_full_soon_or_open` (12-hour boundary)
  - `Validation_uses_the_prototype_sentences`
  - `Max_players_cannot_drop_below_joined`
  - `A_result_needs_a_past_session_and_a_joined_mvp`
- [ ] **Step 2:** Run `dotnet test tests/TroubleCouple.Domain.Tests --filter Sessions`. Expected: FAIL (types missing).
- [ ] **Step 3:** Implement the domain, configuration (snake_case, check constraints for status, platform, audience, title length 1–80, max players 2–32, notes ≤ 500) and the migration.
- [ ] **Step 4:** Run the domain tests and `dotnet test`. Expected: PASS.
- [ ] **Step 5:** Commit `feat(sessions): gaming sessions schema and domain (capacity, waitlist, status)`.

### Task 2: Discord buttons, interaction answers and DMs

**Files:**
- Modify:
  - `IDiscordApi.cs` and `DiscordApi.cs`
  - `IDiscordGateway.cs` (new event record)
  - `DiscordGateway.cs` (`client.ButtonExecuted` → `ButtonPressed`, never auto-acknowledged)
  - `FakeDiscordGateway` is unchanged: tests raise the event
- Test: `server/tests/TroubleCouple.Integrations.Tests/Discord/DiscordApiTests.cs`

**Interfaces:**
- Produces:
  - `record DiscordButton(string CustomId, string Label, bool Primary)`
  - `DiscordOutgoingMessage` gains `IReadOnlyList<DiscordButton>? Buttons = null` and `string? ReplyToMessageId = null`. Buttons are sent as one action row (`components: [{type:1, components:[{type:2, style:1|2, label, custom_id}]}]`). An edit with `Buttons` empty sends `components: []`.
  - `DiscordMention` gains `Users(IReadOnlyList<string> ids)`: `allowed_mentions: { parse: [], users: ids }`
  - `Task RespondToInteractionAsync(string interactionId, string token, string text, CancellationToken)`: `POST /interactions/{id}/{token}/callback` with `{ type: 4, data: { content, flags: 64, allowed_mentions: { parse: [] } } }`
  - `Task SendDirectMessageAsync(string userId, string text, CancellationToken)`: `POST /users/@me/channels { recipient_id }`, then post to that channel. A 403 with code 50007 throws `DiscordApiException`, which the outbox treats as a 4xx that fails at once.
  - `sealed record ButtonPressed(string InteractionId, string Token, string CustomId, string UserId, string Username, IReadOnlyList<string> RoleIds, DateTimeOffset At) : DiscordGatewayEvent(At)`

- [ ] **Step 1:** Write the failing tests:
  - `Buttons_are_sent_as_one_action_row`
  - `An_edit_without_buttons_clears_them`
  - `Interaction_answers_are_ephemeral_and_mention_nobody`
  - `A_dm_opens_the_channel_then_posts`
  - `Closed_dms_throw_a_discord_api_exception`
  - `User_mentions_allow_exactly_those_users`
- [ ] **Step 2:** Run `dotnet test tests/TroubleCouple.Integrations.Tests --filter Discord`. Expected: FAIL.
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** Run. Expected: PASS.
- [ ] **Step 5:** Commit `feat(discord): message buttons, interaction answers, DMs and user mentions`.

### Task 3: Sessions API, Discord post and calendar

**Files:**
- Create in `server/src/TroubleCouple.Application/Sessions/`:
  - `SessionService.cs` (list, detail, create, edit, cancel, join, leave, result)
  - `SessionDtos.cs`
  - `DiscordSessionPost.cs` (`discord.session.post` handler and renderer)
- Create: `server/src/TroubleCouple.Api/Controllers/SessionsController.cs`
- Modify:
  - `StreamService` (`CalendarDto.Sessions` typed as `SessionCalendarDto`)
  - `CommunityEventService` (session-backed events are not created through `/api/events`)
  - `ILiveNotifier` (`SessionsChangedAsync`) and its SignalR implementation (`sessionsChanged`)
- Test: `server/tests/TroubleCouple.Api.IntegrationTests/Sessions/SessionsEndpointsTests.cs`, `SessionJoinTests.cs`

**Interfaces:**
- Consumes: Task 1 domain, Task 2 `DiscordButton`.
- Produces (api.md §10, camelCase):
  - `GET /api/sessions?tab=upcoming|mine|past`:
    - returns `SessionCardDto[]`: `{ id, title, game: { id, name, boxArtUrl }, startsAt, platform, maxPlayers, joined, waiting, status, shownStatus, host: { id, name }, voice: { id, name } | null, audience, notes, players: [{ name, avatarUrl }] (first 8 joined), me: "joined" | "waitlisted" | null, myPosition }`
    - upcoming: not past, not cancelled, ascending
    - mine: upcoming where I am host or participant
    - past: descending, adding `{ result, mvp: { name } | null }`
  - `GET /api/sessions/{id}`: `SessionDetailDto` = card + `{ etag, playersAll: [{ participantId, name, avatarUrl, host, me, source }], waitlist: [{ participantId, name, position }], discordUrl: string | null }`
  - `POST /api/sessions`:
    - body `{ categoryId, title, date, time, platform, maxPlayers, voiceChannelId, audience, notes, addMe }`, with date and time in workspace time
    - returns 201 detail
    - the host is the current user; `addMe` joins them as a hub user
    - queues `discord.session.post` when Discord is connected and a session channel is set
    - creates the community event
  - `PUT /api/sessions/{id}`: same body without `addMe`, `If-Match` etag. Answers 412 "This session changed in another tab. Reload to see the latest version".
  - `POST /api/sessions/{id}/cancel`: 200 detail
  - `POST /api/sessions/{id}/join` → `{ status, position }`; `DELETE /api/sessions/{id}/join` → `{ status: "left" }`. Both are for the current hub user.
  - `PUT /api/sessions/{id}/result`: `{ result, mvpParticipantId }`
  - Join and leave live in `SessionService.JoinCoreAsync(Guid sessionId, Guid? memberId, Guid? userId, string source) → JoinResult` and `LeaveCoreAsync(Guid sessionId, Guid? memberId, Guid? userId) → LeaveResult`. Each runs `BeginTransactionAsync` → `LockSessionAsync` → load with participants → domain call → save → commit, then queues the post edit. Task 4 adds the promotion DM here.
  - `SessionCalendarDto(Guid Id, string Title, string Game, DateTimeOffset StartsAt)`
  - `DiscordSessionPost.Type = "discord.session.post"`: posts or edits the message (`SetDiscordMessage`); a 404 on edit posts anew, as the schedule post does.
  - Permissions: list, detail, join and leave are `[Authorize]`; create, edit, cancel and result need `sessions.write`.

- [ ] **Step 1:** Write the failing tests:
  - `Sessions_are_listed_per_tab_with_shown_status_and_my_state`
  - `Creating_validates_posts_to_discord_and_adds_a_community_event` (the post body has the embed text and both buttons)
  - `Max_players_cannot_drop_below_joined_and_stale_edits_are_refused`
  - `Cancelling_edits_the_post_and_removes_the_community_event`
  - `Two_joins_for_the_last_slot_fill_it_once`: two hub users, max players = joined + 1, `Task.WhenAll` of two POSTs → one `joined`, one `waitlisted` 1
  - `Join_and_leave_answer_the_state_and_update_the_post`
  - `A_result_and_mvp_complete_a_past_session`
  - `The_stream_calendar_includes_sessions`
  - `Moderators_without_the_sessions_area_cannot_create`
- [ ] **Step 2:** Run `dotnet test tests/TroubleCouple.Api.IntegrationTests --filter Sessions`. Expected: FAIL.
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** Run the whole server suite and `dotnet format --verify-no-changes`. Expected: PASS.
- [ ] **Step 5:** Commit `feat(sessions): sessions API, Discord post with Join/Leave buttons, calendar sessions`.

### Task 4: Discord buttons, promotion DM and the reminder

**Files:**
- Create in `server/src/TroubleCouple.Application/Sessions/`:
  - `SessionInteractionHandler.cs`, called by `DiscordEventHandler` for `ButtonPressed` whose custom id starts with `session:`
  - `SessionNotifications.cs`, holding the `discord.session.dm` and `discord.session.reminder` handlers and `QueuePromotionAsync`
- Create: `server/src/TroubleCouple.Infrastructure/Jobs/SessionJobs.cs` (every minute: reminders due within 30 minutes)
- Test: `server/tests/TroubleCouple.Api.IntegrationTests/Sessions/SessionDiscordTests.cs`

**Interfaces:**
- Consumes:
  - Task 2: `ButtonPressed`, `RespondToInteractionAsync`, `SendDirectMessageAsync`, `DiscordMention.Users`
  - Task 3: `SessionService.JoinCoreAsync` / `LeaveCoreAsync`. Task 4 makes `LeaveCoreAsync` call `SessionNotifications.QueuePromotionAsync` when `LeaveResult.Promoted` has a Discord member
  - Phase 8: `CommunityMembers.DiscordAsync` and `SaveRetryingConflictAsync`, to find or create the member by Discord user id
- Produces:
  - The interaction answer is sent first, within 3 s, with the Global Constraints sentences. Then the post edit is queued.
  - The audience check uses `ButtonPressed.RoleIds` against `discord_roles` plain names.
  - `discord.session.dm` (payload `{ memberDiscordUserId, sessionId }`): sends the promotion DM. A member without a Discord id (a hub user) gets no DM.
  - `discord.session.reminder`: one reply to the post (`ReplyToMessageId`) with mentions of the joined Discord players. Without a post or players, nothing is sent and the reminder is still marked sent.
  - The `sessionsChanged` realtime message goes out after every button change.

- [ ] **Step 1:** Write the failing tests:
  - `A_join_button_adds_the_member_and_answers_ephemerally`
  - `Audience_is_enforced_from_discord_roles_and_double_clicks_are_idempotent`
  - `Buttons_on_a_cancelled_or_started_session_answer_and_change_nothing`
  - `A_promotion_queues_one_dm_and_a_post_edit`
  - `Closed_dms_are_logged_not_retried`
  - `The_reminder_is_sent_once_thirty_minutes_before_and_mentions_the_players`
  - `No_reminder_for_a_cancelled_session`
- [ ] **Step 2:** Run. Expected: FAIL.
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** Run the whole server suite. Expected: PASS.
- [ ] **Step 5:** Commit `feat(sessions): Discord Join/Leave buttons, waitlist promotion DM, 30-minute reminder`.

### Task 5: Sessions page

**Files:**
- Create in `web/src/features/sessions/`: `api.ts`, `format.ts`, `SessionsPage.tsx`, `SessionCard.tsx`, `SessionHero.tsx`, `JoinButton.tsx`, `SessionModal.tsx`, `PastSessions.tsx`, `SessionsPage.test.tsx`
- Modify:
  - `app/router.tsx`: `sessions` replaces the placeholder
  - `lib/realtime.ts`: `sessionsChanged` invalidates `["sessions"]` and the streams calendar

**Interfaces:**
- Consumes: the Task 3 DTOs.
- Produces:
  - Tabs with counts.
  - Upcoming: the hero for the first session, then `.g.c3` of `gcard` for the rest.
  - Joined by me, or the empty state.
  - Past: a table with Session (art, title, game), Date, Players `{joined}/{max}`, Result, MVP.
  - `JoinButton` (prototype `joinBtn`):
    - joined: "You're in" badge plus Leave
    - waitlisted: "Leave waitlist"
    - full: "Join waitlist"
    - otherwise: Join
    - Join and Leave toasts with Undo (7 s), as in Global Constraints
  - `?session={id}` opens `SessionModal`, which holds:
    - art, title, the "Ddd d Mmmm at HH:mm · Platform · Voice" line, notes, "Players · n of max"
    - player tiles with Host and You badges, up to 6 "Open slot" tiles, the waitlist tags
    - "Copy invite", which copies `discordUrl` and is hidden when null
    - the join button
  - `SessionCard` art uses `GameArt` with the game name.

- [ ] **Step 1:** Write the failing tests:
  - `upcoming shows the next session as the hero and the rest as cards`
  - `the status badge is full soon or open`
  - `joining says so and undo leaves again`
  - `a full session offers the waitlist and says the number`
  - `joined by me is empty with a way back`
  - `past sessions show result and mvp`
  - `the session modal lists players open slots and the waitlist`
  - `sessionsChanged refreshes the list` (in `lib/realtime.test.ts`)
- [ ] **Step 2:** Run `npx vitest run src/features/sessions`. Expected: FAIL.
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** Run `npx vitest run`, `npx tsc -b`, `npm run lint`. Expected: PASS.
- [ ] **Step 5:** Commit `feat(web): Sessions page with hero, cards, tabs, join and waitlist, detail modal`.

### Task 6: Session form, cancel, result, entry points and calendar

**Files:**
- Create in `web/src/features/sessions/`: `SessionFormModal.tsx`, `ResultModal.tsx`, `SessionFormModal.test.tsx`
- Modify:
  - `SessionsPage.tsx` (`?new=1`, `?edit=1&session=id`)
  - `TopBar.tsx`: "Plan a gaming session" → `/sessions?new=1`
  - `OverviewPage.tsx`: the "Plan a session" quick action → `/sessions?new=1`
  - `features/streams/Calendar.tsx` and `api.ts` (`.ev.sess` links)
- Test: `SessionFormModal.test.tsx`, plus a calendar test in `StreamsPage.test.tsx`

**Interfaces:**
- Consumes: Task 3 create, edit, cancel and result; `CategorySelect` from streams; `Stepper`, `Switch`, `Select`; `GET /api/discord/channels` (voice channels).
- Produces:
  - **The form** (prototype `sessionForm`):
    - fields: Game (`CategorySelect`), "Session title", Date and "Start time" (default 2 days ahead at 21:00), "Max players" stepper (2–32, default 4), Platform, "Voice channel" (Discord voice channels, or a disabled "Connect Discord to pick a voice channel"), "Who can join", "Notes for players", "Add me as a player" (default on, new sessions only)
    - title "Schedule a gaming session" / "Edit session"
    - buttons "Schedule session" / "Save changes"
    - client-side the same validation sentences; server field errors are shown under their field
  - **Edit** (D12): reuses the form. Its footer adds "Cancel session", which asks once more ("Click again to cancel") the way streams' Delete does.
  - **Add result** (D12): on past rows the host or a `sessions.write` user sees "Add result". It opens `ResultModal` with "Result" (text ≤ 200) and "MVP" (a select of the joined players).
  - **Calendar:** sessions appear as `.ev.sess` `<a>` with time and game, linking to `/sessions?session={id}`.

- [ ] **Step 1:** Write the failing tests:
  - `schedule a session validates and announces where it was posted`
  - `edit keeps the values and saves with the etag`
  - `cancel asks once more`
  - `add result picks an mvp from the players`
  - `the create menu and overview open the form`
  - `the calendar shows sessions as links`
- [ ] **Step 2:** Run. Expected: FAIL.
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** Run the full web suite, tsc and lint. Expected: PASS.
- [ ] **Step 5:** Commit `feat(web): session form with edit and cancel, results and MVP, create entry points, sessions on the calendar`.

### Task 7: Discord roles from the hub (owner request 30 Nov 2026)

**Files:**
- Modify:
  - `IDiscordApi` / `DiscordApi` (`CreateRoleAsync`, `EditRoleAsync`, `DeleteRoleAsync`)
  - `DiscordService` and `DiscordController`
  - `web/src/features/discord/DiscordPage.tsx` (Roles card)
- Create: `web/src/features/discord/RoleModal.tsx`
- Test: `server/tests/TroubleCouple.Api.IntegrationTests/Discord/DiscordRolesTests.cs`, `web/src/features/discord/RoleModal.test.tsx`

**Interfaces:**
- Produces:
  - `POST /api/discord/roles`: `{ name, color, hoist, mentionable }` → 201 `DiscordRoleDto`
  - `PUT /api/discord/roles/{id}`: same body
  - `DELETE /api/discord/roles/{id}`: 204
  - All three need `discord.write`.
  - **Discord is called directly**, so the team sees the answer, as with member actions (ADR-014). The `discord_roles` row is updated at once, and the next 5-minute refresh confirms it. Each action is written to the audit log.
  - **Validation:**
    - name 1–100, "Give the role a name"
    - color `#rrggbb`, default `#99aab5`
    - managed roles (bots, Twitch Subscriber) and `@everyone` refuse with 409 "Discord manages this role."
    - a role at or above TC Bot's highest role refuses with 409 "TC Bot can only change roles below its own. Move TC Bot's role up in Discord."
    - other Discord refusals answer 409 "Discord refused: {message}"
  - **New roles** are created without permissions (`permissions: "0"`). The hub never grants permissions.
  - **Roles card:**
    - a "New role" button
    - each row opens `RoleModal`: Name, Color (preset swatches plus a hex field), "Show separately in the member list" (hoist), "Anyone can @mention this role"
    - Delete asks once more ("Click again to delete")
    - toasts: "Role created | {name} is now on the Discord server.", "Role saved", "Role deleted"
    - `data-added` on the new controls

- [ ] **Step 1:** Write the failing tests:
  - `Creating_a_role_calls_discord_without_permissions_and_stores_it`
  - `Editing_and_deleting_a_role`
  - `Managed_and_higher_roles_are_refused`
  - `Moderators_without_discord_write_cannot_change_roles`
  - web: `new role validates and announces itself`
  - web: `delete asks once more`
- [ ] **Step 2:** Run. Expected: FAIL.
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** Run the server and web suites. Expected: PASS.
- [ ] **Step 5:** Commit `feat(discord): create, edit and delete Discord roles from the hub`.

### Task 8: Visual comparison, docs, exit

**Files:**
- Create: `web/e2e/sessions-fixture.ts` (prototype `sessions`, `pastSessions`, `S.me` = TroubleCouple, at the prototype's NOW)
- Modify: `web/e2e/visual.spec.ts`: Sessions at 1440 / 900 / 390, all three tabs on Upcoming. Hidden: game art, avatars' initials colours if they differ, relative times, and `[data-added]`.
- Modify docs:
  - `api.md` §10: actual DTOs, the 409 and 412 sentences
  - `database.md` §3.6: `session_participants.user_id`, the participant id, and the one-of check
  - `integrations.md` §2.5: buttons, answers, DM, reminder
  - `README.md`: "Gaming sessions", and "Discord roles from the hub" under Discord
  - `development-roadmap.md`: Phase 9 status (with roles from the hub and the Phase 8 follow-ups), and a new Phase 9b "VODs and AI clip suggestions" (owner request 30 Nov 2026), planned separately
  - `adr/015-gaming-sessions.md`:
    - capacity under a row lock
    - hub users as participants by `user_id`
    - button answers over REST, the rest through the outbox
- [ ] **Step 1:** Run `npx playwright test`. Expected: the new comparisons FAIL until the page matches; fix until they PASS at 2 %.
- [ ] **Step 2:** Run the whole verification: `dotnet format --verify-no-changes`, `dotnet test`, `npx vitest run`, `npx tsc -b`, `npm run lint`, `npx playwright test`. Expected: all PASS.
- [ ] **Step 3:** Commit `docs: gaming sessions phase (ADR-015); visual comparison for the Sessions page`.
- [ ] **Step 4 (owner):** The exit check:
  1. Schedule a session in the hub; the post appears in #looking-for-group with Join and Leave.
  2. Click Join in Discord from a second account. The ephemeral answer appears and the player shows in the hub at once.
  3. Fill the session, join again from a third account (waitlist), leave with the second: the third is promoted and gets a DM.
