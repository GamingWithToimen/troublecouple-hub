# Phase 10: Notifications and search, implementation plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** the bell, Discord DMs and the weekly report follow the notification matrix; global search and the `/`, `S`, `G` keys work.

**Architecture:** One `NotificationService.RaiseAsync` is the only way to notify. It reads the matrix, adds a `notifications` row (in-app) and an outbox message `discord.notification.dm` per recipient, and pushes `notification` over SignalR after the save. Callers raise in the same unit of work as their own change, so a rollback also drops the notification. Search is one read-only endpoint with one bounded query per source.

**Tech Stack:** existing. No new dependencies. One EF migration.

**Spec:** `docs/development-roadmap.md` Phase 10; `docs/api.md` (`/api/search`, `/api/notifications`, `/api/shell`); `docs/database.md` (`notifications`, retention 90 days); `docs/architecture.md` §7; decisions D2c, D18b; prototype `app.js` (`notifs`, `doSearch`, `searchIndex`, keydown handler).

## Decisions needed from the owner (recorded as D33 and D34 before Task 1)

- **D33, who gets the DMs.** The hub has one shared account (D2c) and no Discord user on it. Proposal: Settings → Notifications gets "Send Discord DMs to", at most 2 server members picked from Discord. Nobody picked = no DMs.
- **D34, when the weekly report goes out.** Proposal: Monday 09:00 workspace time, over the previous Monday–Sunday, compared with the week before. A week without streams sends nothing.

## Global Constraints

- Email stays disabled (D18b).
- `notifications`: `id`, `user_id` FK cascade, `type`, `icon`, `title` jsonb (array of `{text, bold}`; never HTML), `link`, `dedupe_key` nullable, `created_at`, `read_at`. Indexes: (user_id, created_at desc), partial where `read_at is null`, unique (user_id, dedupe_key).
- Retention: 90 days. Chat text is never stored in a notification (D17).
- Quiet hours hold back DMs only. The bell still fills. A DM held back is dropped, not sent later, except `integration_attention`, which is postponed to the end of quiet hours.
- Quiet hours may cross midnight; start inclusive, end exclusive, in workspace time.
- Search: `q` trimmed, 1–100 characters, case-insensitive, `%` and `_` literal, max 8 results. Order: pages, streams, clips, members, sessions. Archived clips and deleted streams never appear.
- Keys are ignored while typing (input, textarea, select, contenteditable), with Ctrl, Alt or Meta, or while an overlay is open.

| Event | Raised from | Text (bold marked) | Link |
|---|---|---|---|
| `stream_starts_soon` | new minute job, 30 min before | **{title}** starts in 30 minutes | `/streams?stream={id}` |
| `new_follower` | `CommunityEventIngest` channel.follow | **{name}** followed | `/community?member={id}` |
| `new_subscriber` | `channel.subscribe` (not gift), `.message`, `.gift` | **{name}** subscribed / resubscribed ({n} months) / gifted {n} subs | `/community` |
| `new_clip` | `ClipSyncService` | **{creator}** created a clip: "{title}"; several: **{n} new clips** to review | `/clips` |
| `automod_held` | `ModerationQueueService.HoldOnceAsync` | AutoMod held a message from **{name}** | `/community` |
| `session_joined` | `SessionService.JoinCoreAsync`, community members only | **{name}** joined {title} | `/sessions?session={id}` |
| `integration_attention` | `TwitchTokenStore.MarkInvalidAsync`, `DiscordConnection.GuardAsync`, outbox gave up | **{provider}** needs attention: {reason} | `/settings/integrations` |
| `weekly_report` | new job (D34) | Last week: **{avg} average viewers**, {hours} h streamed, {followers} new followers | `/analytics` |

## Review Focus

1. EventSub redelivers the same follow or hold: one notification, not two (Task 2).
2. A failing DM must not raise `integration_attention` with another DM, which would loop (Task 3).
3. A follow storm: at most 5 DMs per event type per 10 minutes; the bell still gets every row (Task 3).
4. Searching `100%` or `_` finds literal text instead of everything (Task 5).
5. The API was down at Monday 09:00 or restarts at 09:05: the report still goes out, once (Task 4).

---

### Task 1: Notification storage, API and bell

**Files:** create `Domain/Users/Notification.cs`, `Application/Notifications/NotificationService.cs`, `Api/Controllers/NotificationsController.cs`, migration `Notifications`, `web/src/features/notifications/{api.ts,NotificationsMenu.tsx,NotificationsMenu.test.tsx}`; modify `IAppDbContext`, `AppDbContext`, `PreferencesConfiguration`, `ILiveNotifier`, `SignalRLiveNotifier`, `NullLiveNotifier`, `web/src/lib/realtime`, `TopBar.tsx`. Test: `Api.IntegrationTests/Notifications/NotificationsEndpointsTests.cs`.

**Interfaces, produces:**
- `record NotificationDraft(string Type, string Icon, IReadOnlyList<NotificationSpan> Title, string Link, string? DedupeKey)`; `record NotificationSpan(string Text, bool Bold)`
- `Task NotificationService.RaiseAsync(NotificationDraft draft, CancellationToken ct)`: adds rows, does not save
- `Task ILiveNotifier.NotificationAsync(CancellationToken ct)`
- `GET /api/notifications?page=` → `{ items, page, totalPages, unread }`, 20 per page; `POST /api/notifications/read-all` → 204

- [ ] Failing tests: `Raise_respects_the_in_app_cell`, `Raise_twice_with_the_same_dedupe_key_keeps_one_row`, `List_is_newest_first_and_only_mine`, `Read_all_sets_read_at_once`, `Anonymous_gets_401`; web: unread dot only when `unread > 0`, "Mark all as read" clears it, empty state unchanged, an item navigates to its link
- [ ] Run `dotnet test --filter Notifications` and `npm test`: FAIL
- [ ] Implement; bold spans render as `<b>`, never `dangerouslySetInnerHTML`
- [ ] Run both: PASS. Commit `feat(notifications): storage, API and bell`

### Task 2: Raise the events

**Files:** modify the sources in the table; create `Infrastructure/Jobs/NotificationJobs.cs` (minute tick, `Jobs:Enabled` like `SessionJobs`). Test: `Notifications/NotificationEventsTests.cs`.

**Interfaces, consumes:** `RaiseAsync`. **Dedupe keys:** `follow:{messageId}`, `sub:{messageId}`, `clip:{batch's first clip id}`, `hold:{twitch message id}`, `join:{session}:{member}`, `soon:{stream}:{startsAt}`, `attention:{provider}:{code}:{date}`.

- [ ] Failing tests: one per event in the table with its exact text and link; `Redelivered_follow_notifies_once`; `Gifted_sub_to_a_receiver_does_not_notify`; `Hub_user_joining_own_session_does_not_notify`; `Moved_stream_notifies_for_the_new_time`; `Failed_dm_outbox_message_does_not_raise_attention`
- [ ] Run: FAIL. Implement. The existing clip toast stays
- [ ] Run: PASS. Commit `feat(notifications): raise the eight events`

### Task 3: Discord DMs and recipients (D33)

**Files:** create `Application/Notifications/NotificationDmHandler.cs`, `Domain/Users/QuietHours.cs`; modify `NotificationService`, `UserPreferences` (`DmRecipientIds`, max 2), `MeService`, `SettingsPage.tsx`. Tests: `Domain.Tests/Users/QuietHoursTests.cs`, `Notifications/NotificationDmTests.cs`.

**Interfaces, produces:** outbox type `discord.notification.dm`, payload `(string DiscordUserId, Guid? NotificationId, string Text, string EventType)`; `static bool QuietHours.Contains(TimeOnly now, TimeOnly start, TimeOnly end)`; `GET /api/me/notification-preferences` gains `dmRecipients`, PUT accepts `dmRecipientIds`.

- [ ] Failing tests: `QuietHours` at 01:00 true, 08:59 true, 09:00 false, 23:00–07:00 at 02:00 true; `Dm_goes_to_each_recipient`; `No_recipients_no_dm`; `Discord_not_connected_no_dm`; `Dm_in_quiet_hours_is_dropped`; `Attention_in_quiet_hours_waits_until_the_end`; `Sixth_follow_in_ten_minutes_sends_no_dm`; `Closed_dms_fail_once_without_retry`; `Recipient_outside_the_server_is_400`
- [ ] Run: FAIL. Implement; the picker lists server members, not bots
- [ ] Run: PASS. Commit `feat(notifications): Discord DMs with quiet hours`

### Task 4: Weekly report (D34) and retention

**Files:** create `Application/Notifications/WeeklyReportService.cs`; modify `NotificationJobs`. Test: `Notifications/WeeklyReportTests.cs`.

**Interfaces, consumes:** `AnalyticsService`, `RaiseAsync`. Dedupe key `weekly:{ISO year}-{week}`; due any time from Monday 09:00 until Tuesday 00:00.

- [ ] Failing tests: `Sends_on_monday_0900`, `Restart_at_0905_sends_once`, `Late_start_on_monday_still_sends`, `Tuesday_sends_nothing`, `Week_without_streams_sends_nothing`, `Clock_change_week_uses_workspace_time`, `Notifications_older_than_90_days_are_deleted`
- [ ] Run: FAIL. Implement. Run: PASS. Commit `feat(notifications): weekly report and retention`

### Task 5: Global search and keyboard shortcuts

**Files:** create `Application/Search/SearchService.cs`, `Api/Controllers/SearchController.cs`, `web/src/features/search/{useGlobalSearch.ts,GlobalSearch.tsx,GlobalSearch.test.tsx}`, `web/src/app/useShortcuts.ts` with test; modify `TopBar.tsx`, `AppShell.tsx`. Test: `Search/SearchEndpointTests.cs`.

**Interfaces, produces:** `GET /api/search?q=` → `[{ kind, icon, label, sub, link }]`; each source is skipped without its read permission. Pages come from `NAV` in the web app and are merged there before the cap of 8. Links: `/streams?stream={id}`, `/clips?clip={id}`, `/community?member={id}`, `/sessions?session={id}`.

- [ ] Failing tests: each source found by name; `Percent_and_underscore_are_literal`; `Archived_clips_and_deleted_streams_are_left_out`; `At_most_eight`; `Blank_is_empty`; `Over_100_characters_is_400`; `Anonymous_gets_401`; web: 200 ms debounce, Enter opens the first result and clears the field, arrow keys move, Escape closes, empty state 'Nothing found for "{q}"' / "Try a game, a stream title or a member name.", a slow older answer never replaces a newer one; `/` focuses, `S` opens `/streams?new=1`, `G` opens `/sessions?new=1`, nothing while typing, with Ctrl, or with a modal open
- [ ] Run: FAIL. Implement (combobox/listbox roles). Run: PASS. Commit `feat(search): global search and shortcuts`

### Task 6: Documentation and checks

**Files:** `docs/{api,database,integrations,open-decisions,development-roadmap}.md`, `docs/adr/016-notifications.md`, `README.md`, visual spec.

- [ ] `./dev.ps1 test`, `./dev.ps1 lint`, `npm run build`: all pass
- [ ] Check in Claude in Chrome on localhost:5173 at 1440, 900 and 390 px
- [ ] Update docs, commit `docs: notifications and search phase (ADR-016)`
- [ ] **Owner exit check:** follow from a second account → the bell updates without reload and, outside quiet hours, a DM arrives when that cell is on; `/` finds a stream; `S` and `G` open their forms
