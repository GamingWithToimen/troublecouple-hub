# Phase 6: Content & Clips, implementation plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** a clip made on Twitch shows up in the hub within 5 minutes, where the team reviews it (Processing → Published / Draft / Archived), finds it with filters that live in the URL, and sees recent clips on the Overview.

**Architecture:**
- **Sync:** a hosted `ClipJobs` service runs `ClipSyncService`:
  - new clips every 5 minutes (last 48 h window)
  - highlights every 30 minutes
  - view refresh hourly for clips younger than 30 days, daily for older ones
  "Sync from Twitch" runs the same code at once. Reads use the app access token where Helix allows it (integrations.md §1).
- **Review workflow (D6):**
  - The status is hub-only for clips.
  - Archiving a **highlight** deletes it on Twitch through an outbox message delayed by the 7-second Undo window (same pattern as stream delete, ADR-011).
- **Realtime:** the sync pushes `clipsChanged` over the existing SignalR hub (ADR-012). The client invalidates `["clips"]` and shows a "New clip" toast when the user's `new_clip`/`in_app` preference is on.
- **Frontend:** a Clips page in the prototype's layout. Filters are kept in the URL query. Overview "Recent clips" and the Clips nav badge use the same API.

**Tech Stack:** existing (.NET 10, EF Core, PostgreSQL, React, TanStack Query, SignalR). No new dependencies. PostgreSQL extension `pg_trgm` is enabled by the migration.

**Spec:**
- `docs/development-roadmap.md` Phase 6 (roadmap numbering "Phase 5: Content & Clips")
- `docs/api.md` §7
- `docs/database.md` §3.4
- `docs/integrations.md` §1 (clip sync, view refresh, highlights)
- `docs/design-analysis.md` (`/clips`, clip preview modal, nav badges, empty states)
- decisions D4, D5, D6 (`open-decisions.md` §0)
- prototype: `P.clips`, `clipResults`, `filteredClips`, `clipCard`, `clipModal`, `counts()`, Overview "Recent clips" in `troublecouple-hub-design/app.js`

## Global Constraints

- **D4:** "New highlight" opens Twitch's video producer (`https://dashboard.twitch.tv/u/{channelLogin}/content/video-producer`) in a new tab; the new highlight arrives with the next highlight sync. The hub never creates highlights.
- **D5:** no likes, no engagement %. `like_count` is not created. "Best engagement" becomes **"Fastest start"** = views in the first 24 h (`views_first_24h`). The modal tiles are Views · First 24 h · Length.
- **D6:**
  - Statuses are `published`, `processing`, `draft`, `archived`. The label "Processing" stays.
  - Only sync sets `processing`; PATCH may not.
  - For clips, a status change never calls Twitch.
  - For highlights, `archived` queues `twitch.video.delete` delayed by 7 s, and a status change away from `archived` within that window removes the queued message (Undo).
  - Archiving a highlight asks for confirmation first.
- **Archived** items are hidden from the list unless `status=archived` is the filter (design-analysis: "Archived clips are hidden from lists by default").
- **Sync windows (integrations.md §1):**
  - Clips: `GET /helix/clips?broadcaster_id=&started_at=` over the last 48 h, paginated (`first=100`, `after` cursor).
  - View refresh: `GET /helix/clips?id=` with 100 ids per call.
  - Highlights: `GET /helix/videos?user_id=&type=highlight`.
- **New clips** start as `processing`. A re-sync updates title, views and thumbnail but **never** changes `hub_status`.
- **Search** matches title, creator name and game, case-insensitively.
- **Sort values:** `new` (default), `views`, `fast`. Type values: `all`, `clip`, `highlight`. Page size is 24.
- **Copy:** the empty state reads "No clips match these filters", and the counter reads "Showing **n** of m". Card subtitles are "Clipped by {name} · {rel}" for clips and "Exported by TroubleCouple · {rel}" for highlights.
- **Discord parts wait for the Discord phase:** `POST /api/clips/{id}/share`, the #clips feed and the "clip gets 1,000 views" alert. That is why `views_milestone_notified_at` is not created yet.
- **Share to Discord** The modal shows the button disabled with the title "Connect Discord to share clips".
- **New dependencies:** none.

## Review Focus

1. **A clip is synced again (overlapping 48 h windows, or "Sync from Twitch" while the job runs).** Expected: one row; views and title are updated; the review status the team set stays. *Test in Task 3:* `Resync_updates_views_but_keeps_the_review_status`.
2. **Twitch no longer returns a clip (deleted on Twitch).** Expected: the hub keeps the row and its last known numbers; the refresh does not crash on the missing id. *Test in Task 3:* `Refresh_keeps_clips_twitch_no_longer_returns`.
3. **Twitch is unreachable or not connected when "Sync from Twitch" is pressed.** Expected: 409 with a sentence ("Twitch did not answer. Try again in a moment." / "Twitch is not connected. Reconnect it in Settings to sync clips."), and nothing changes. The background job logs and tries again on the next tick. *Test in Task 4:* `Sync_explains_when_twitch_is_unreachable`.
4. **A highlight is archived and Undo is pressed within 7 s.** Expected: no `DELETE /helix/videos` ever reaches Twitch. *Test in Task 4:* `Undo_within_the_window_keeps_the_highlight_on_twitch`.
5. **A hand-edited URL with unknown filter values (`/clips?status=foo&sort=bar&type=x`).** Expected: the page falls back to the defaults for those values and loads; the API is never sent an unknown value. *Test in Task 5:* `unknown filter values in the URL fall back to the defaults`.

---

### Task 1: Schema and domain for clips

**Files:**
- Create: `server/src/TroubleCouple.Domain/Clips/Clip.cs`, `server/src/TroubleCouple.Domain/Clips/ClipStatuses.cs`
- Create: `server/src/TroubleCouple.Infrastructure/Persistence/Configurations/ClipConfiguration.cs`
- Create: migration `Clips` (via `dotnet ef migrations add Clips …`, README command)
- Modify: `server/src/TroubleCouple.Application/Abstractions/IAppDbContext.cs`, `server/src/TroubleCouple.Infrastructure/Persistence/AppDbContext.cs` (`DbSet<Clip> Clips`)
- Test: `server/tests/TroubleCouple.Domain.Tests/Clips/ClipTests.cs`

**Interfaces:**
- Produces:
  - `ClipKinds.Clip = "clip"`, `ClipKinds.Highlight = "highlight"`
  - `ClipStatuses.Published|Processing|Draft|Archived`, and `ClipStatuses.Settable` = the three without Processing
  - `Clip.FromTwitch(string kind, string twitchId, string title, Guid? categoryId, string? gameName, string creatorName, DateTimeOffset createdAtTwitch, int durationSec, int viewCount, string thumbnailUrl, string url, string? videoId, Guid? streamId, DateTimeOffset now)`: status `processing`; `ViewsFirst24h = viewCount` while the clip is under 24 h old.
  - `void Clip.ApplySync(string title, int viewCount, string thumbnailUrl, Guid? categoryId, string? gameName, DateTimeOffset now)`: keeps `HubStatus`; while `now - CreatedAtTwitch < 24 h` it sets `ViewsFirst24h = viewCount`.
  - `void Clip.SetStatus(string status)`: throws `DomainValidationException("status", "Choose Published, Draft or Archived")` for `processing` or unknown values.
  - Columns per database.md §3.4 except `like_count` and `creator_member_id` (D5; community members arrive in the Community phase). Added: `game_name` text null (denormalised for search and display), `video_id` text null, `views_first_24h` int.
  - Indexes: `(created_at_twitch desc)`, `(hub_status)`, unique `twitch_id`, and a GIN `gin_trgm_ops` index on `title`. The migration runs `CREATE EXTENSION IF NOT EXISTS pg_trgm`.

- [ ] **Step 1:** Write the failing domain tests:
  - `New_clips_start_as_processing`
  - `Sync_keeps_the_review_status` (set `draft`, then `ApplySync` → still `draft`, views updated)
  - `Views_in_the_first_24_hours_freeze_after_a_day`: 10 views at 2 h, 50 at 20 h, 90 at 30 h → `ViewsFirst24h == 50`
  - `Processing_cannot_be_set_by_hand`
- [ ] **Step 2:** Run `dotnet test server/tests/TroubleCouple.Domain.Tests --filter Clip`. Expected: FAIL (types missing).
- [ ] **Step 3:** Implement the entity, statuses, configuration and the migration.
- [ ] **Step 4:** Run the domain tests, then the full integration suite, which applies the migration. Expected: PASS.
- [ ] **Step 5:** Commit `feat(domain): clips and highlights with the hub review status (D5, D6)`.

### Task 2: Twitch client for clips, highlights and video delete

**Files:**
- Modify: `server/src/TroubleCouple.Application/Abstractions/ITwitchApi.cs`, `server/src/TroubleCouple.Integrations.Twitch/TwitchApi.cs`
- Test: `server/tests/TroubleCouple.Integrations.Tests/` (same stub pattern as the existing Helix tests)

**Interfaces:**
- Produces:
  - `record TwitchClip(string Id, string Title, string CreatorName, string? GameId, string? VideoId, DateTimeOffset CreatedAt, double Duration, int ViewCount, string ThumbnailUrl, string Url)`
  - `record TwitchHighlight(string Id, string Title, DateTimeOffset CreatedAt, string Duration, int ViewCount, string ThumbnailUrl, string Url)`. Here `Duration` is Twitch's `"1h2m3s"` format, parsed with the existing private `ParseDuration` in `TwitchApi.cs` (used by the past-broadcast import).
  - `Task<IReadOnlyList<TwitchClip>> GetClipsAsync(DateTimeOffset startedAt, CancellationToken ct)`: follows the `pagination.cursor` until it is empty.
  - `Task<IReadOnlyList<TwitchClip>> GetClipsByIdAsync(IReadOnlyList<string> ids, CancellationToken ct)`: chunks of 100.
  - `Task<IReadOnlyList<TwitchHighlight>> GetHighlightsAsync(CancellationToken ct)`
  - `Task DeleteVideosAsync(IReadOnlyList<string> videoIds, CancellationToken ct)`: broadcaster token, `channel:manage:videos` (already requested since Phase 4).
  - Errors map to the existing `TwitchNotConnectedException` / `TwitchApiException`.

- [ ] **Step 1:** Write the failing tests:
  - `Clips_follow_the_pagination_cursor` (2 pages → 3 clips, second request carries `after=`)
  - `Clips_by_id_are_requested_100_at_a_time` (150 ids → 2 requests)
  - `Highlight_durations_become_seconds` (`"1h2m3s"` → 3723)
  - `Delete_videos_sends_the_ids`
- [ ] **Step 2:** Run the tests. Expected: FAIL.
- [ ] **Step 3:** Implement in `TwitchApi.cs` alongside `GetPastBroadcastsAsync`.
- [ ] **Step 4:** Run the tests. Expected: PASS.
- [ ] **Step 5:** Commit `feat(twitch): clips with pagination, clips by id, highlights and video delete`.

### Task 3: Clip sync service and jobs

**Files:**
- Create: `server/src/TroubleCouple.Application/Clips/ClipSyncService.cs`
- Create: `server/src/TroubleCouple.Infrastructure/Jobs/ClipJobs.cs`
- Modify: `server/src/TroubleCouple.Application/Abstractions/ILiveNotifier.cs`, `server/src/TroubleCouple.Api/Hubs/LiveHub.cs` (`clipsChanged`), and the DI registrations in Application and Infrastructure
- Test: `server/tests/TroubleCouple.Api.IntegrationTests/Clips/ClipSyncTests.cs`

**Interfaces:**
- Consumes: Task 1 `Clip`, Task 2 client methods; the existing category lookup (`ITwitchApi.GetCategoryAsync` plus the `Category` cache table used by the stream form).
- Produces:
  - `record ClipSyncResult(int Added, int Updated)`
  - `ClipSyncService.SyncRecentAsync(CancellationToken)`: 48 h window, clips and highlights.
  - `ClipSyncService.SyncHighlightsAsync(CancellationToken)`
  - `ClipSyncService.RefreshViewsAsync(bool includeOlderThan30Days, CancellationToken)`
  - `ILiveNotifier.ClipsChangedAsync(int added, string? title, string? creatorName, CancellationToken)`: SignalR message `clipsChanged` with `{ added, title, creatorName }`.
  - Stream match: a clip links to the ended or live stream whose `[ActualStartedAt ?? StartsAt, ActualEndedAt ?? StartsAt + DurationMin]` contains `CreatedAt`. Otherwise it stays unlinked.
  - Unknown `GameId`s are looked up once and added to `categories`.
  - `ClipJobs` (`BackgroundService`, off with `Jobs:Enabled=false`): every 5 min `SyncRecentAsync`; every 6th tick `SyncHighlightsAsync`; every 12th tick `RefreshViewsAsync(false)`; once a day at 03:00 Amsterdam time `RefreshViewsAsync(true)`. It catches and logs `TwitchApiException`/`TwitchNotConnectedException` and continues.
  - The notifier is called only when `Added > 0`.

- [ ] **Step 1:** Write the failing integration tests (stubbed Helix as in `EventSubTests`):
  - `New_clips_arrive_as_processing_linked_to_their_stream_and_game`
  - `Resync_updates_views_but_keeps_the_review_status`
  - `Refresh_keeps_clips_twitch_no_longer_returns`
  - `Highlights_are_stored_as_kind_highlight`
  - `New_clips_are_pushed_once` (a fake notifier records one call with added = 2; a second sync records none)
- [ ] **Step 2:** Run `dotnet test … --filter ClipSync`. Expected: FAIL.
- [ ] **Step 3:** Implement the service, the notifier method and the job. Upsert by `twitch_id` in one `SaveChanges` per sync.
- [ ] **Step 4:** Run the tests. Expected: PASS.
- [ ] **Step 5:** Commit `feat(clips): sync clips and highlights every few minutes, refresh views, link streams and games, push new clips`.

### Task 4: Clips API and highlight archive

**Files:**
- Create: `server/src/TroubleCouple.Application/Clips/ClipService.cs`, `server/src/TroubleCouple.Application/Clips/TwitchVideoDeleteHandler.cs`
- Create: `server/src/TroubleCouple.Api/Controllers/ClipsController.cs`
- Test: `server/tests/TroubleCouple.Api.IntegrationTests/Clips/ClipsEndpointsTests.cs`

**Interfaces:**
- Consumes: Task 1 and Task 3 (`ClipSyncService.SyncRecentAsync` for `POST /sync`).
- Produces (api.md §7, updated in Task 7):
  - `GET /api/clips?q=&type=all|clip|highlight&game=&status=all|published|processing|draft|archived&sort=new|views|fast&page=1` returns `ClipPageDto(IReadOnlyList<ClipDto> Items, int Page, int TotalPages, int Total, int Matching, ClipFacetsDto Facets)`.
    - `ClipFacetsDto(int All, int Clips, int Highlights, IReadOnlyList<string> Games, long TotalViews)`. The facets ignore the type filter, as the prototype's segment counts do, and exclude archived items.
    - Unknown filter values → 400 validation with the field name.
  - `ClipDto(Guid Id, string Kind, string Title, string? Game, string CreatorName, DateTimeOffset CreatedAt, int DurationSec, int Views, int ViewsFirst24h, string Status, string ThumbnailUrl, string Url, Guid? StreamId)`
  - `GET /api/clips/{id}` → `ClipDto`; `PATCH /api/clips/{id}` `{ status }` → `ClipDto` (`clips.write`)
  - `GET /api/clips/to-review` → `{ count }`, which counts processing + draft (prototype `counts()`)
  - `POST /api/clips/sync` → `ClipSyncResult` (`clips.write`). 409 sentences as in Review Focus 3.
  - Outbox type `twitch.video.delete`, aggregate `clip`, payload `{ videoId }`, delay `TwitchSchedule.UndoWindow`. The handler calls `DeleteVideosAsync`. On 404 it succeeds, because the video is already gone.

- [ ] **Step 1:** Write the failing tests:
  - `List_filters_searches_sorts_and_counts` (search hits creator and game; `sort=fast` orders by `ViewsFirst24h`)
  - `Archived_items_only_show_when_asked_for`
  - `Unknown_filter_values_are_rejected_with_the_field`
  - `Processing_cannot_be_set`
  - `Archiving_a_clip_never_calls_twitch` (no outbox row)
  - `Archiving_a_highlight_deletes_it_on_twitch_after_the_undo_window` (outbox row due at now + 7 s; the processor run after the clock advances sends DELETE)
  - `Undo_within_the_window_keeps_the_highlight_on_twitch`
  - `To_review_counts_processing_and_draft`
  - `Sync_explains_when_twitch_is_unreachable`
  - `Clips_need_clips_read` (a moderator without the clips area → 403)
- [ ] **Step 2:** Run the tests. Expected: FAIL.
- [ ] **Step 3:** Implement the service, controller and handler. The search uses `EF.Functions.ILike` on title, creator name and game name.
- [ ] **Step 4:** Run the tests. Expected: PASS.
- [ ] **Step 5:** Commit `feat(clips): clips API with filters, facets and review status; archiving a highlight deletes it on Twitch after Undo (D6)`.

### Task 5: Clips page and preview modal

**Files:**
- Create: `web/src/features/clips/api.ts`, `ClipsPage.tsx`, `ClipCard.tsx`, `ClipModal.tsx`, `filters.ts`, `ClipsPage.test.tsx`
- Modify: `web/src/app/router.tsx` (replace the placeholder), `web/src/lib/realtime.ts` (`clipsChanged` → invalidate `["clips"]`)

**Interfaces:**
- Consumes: Task 4 DTOs (mirror them as TS interfaces `Clip`, `ClipPage`, `ClipFacets`).
- Produces:
  - `useClips(filters)`, `useClip(id)`, `useSetClipStatus()` (optimistic, as in design-analysis), `useSyncClips()`, `useToReview()`
  - `ClipCard({ clip, onOpen })` for reuse by the Overview in Task 6
  - `parseFilters(URLSearchParams): ClipFilters` and `toParams(ClipFilters)` in `filters.ts`; unknown values become defaults
  - `ClipFilters = { q: string; type: "all"|"clip"|"highlight"; game: string; status: "all"|ClipStatus; sort: "new"|"views"|"fast"; view: "grid"|"list"; page: number }`
- Page per prototype `P.clips`:
  - Header text: "{n} clips and highlights with {kf(views)} total views. Clips made by your community appear here within a few minutes."
  - Buttons: Sync from Twitch (toast with the result), New highlight (D4 link).
  - Twitch banner.
  - Filter bar: search, type segment with counts, game select, status select, sort select (Newest first / Most viewed / Fastest start), grid/list.
  - Result row and Clear filters, the grid or list, the empty state, and pages when `totalPages > 1`.
  - `?clip={id}` opens the modal.
- Modal per `clipModal` with D5 tiles and a status select:
  - Archiving a highlight first asks "Archive this highlight? It will be deleted on Twitch." and then shows a 7 s Undo toast.
  - Archiving a clip shows Undo immediately.
  - Copy link copies `clip.url`. Share to Discord is disabled (Global Constraints).

- [ ] **Step 1:** Write the failing tests:
  - `filters live in the URL and survive a reload`
  - `unknown filter values in the URL fall back to the defaults`
  - `type segment shows counts and Clear filters resets everything`
  - `no matches shows the empty state with Clear all filters`
  - `the modal changes the status with Undo`
  - `archiving a highlight asks first and says it is deleted on Twitch`
  - `Copy link copies the Twitch URL`
  - `Sync from Twitch reports what arrived`
- [ ] **Step 2:** Run `npx vitest run src/features/clips`. Expected: FAIL.
- [ ] **Step 3:** Implement. Reuse `GameArt` behind the thumbnail as a fallback when the image fails, and the existing `.media`, `.mgrid` and `.mlist` CSS.
- [ ] **Step 4:** Run the tests, `npm run lint` and `npx tsc -b`. Expected: PASS and clean.
- [ ] **Step 5:** Commit `feat(web): Content & Clips page with filters in the URL, grid and list, preview modal and review status`.

### Task 6: Overview recent clips, nav badge and new-clip notification

**Files:**
- Modify: `web/src/features/overview/OverviewPage.tsx`, `web/src/components/layout/Sidebar.tsx`, `web/src/lib/realtime.ts`, `web/src/app/AppShell.tsx` (or wherever the realtime connection gets its toast access)
- Test: `OverviewPage.test.tsx`, `AppShell.test.tsx`, `realtime.test.ts`

**Interfaces:**
- Consumes: Task 5 `ClipCard`, `useClips`, `useToReview`; Task 3 `clipsChanged` payload `{ added, title, creatorName }`; `GET /api/me/notification-preferences` (existing) for `new_clip`/`in_app`.
- Produces:
  - **Overview "Recent clips":** the 4 newest `published` clips (`status=published&sort=new`), shown in the prototype's `mgrid` with `minmax(180px,1fr)`. The existing empty state stays for zero.
  - **Quick action "Review clips":** gets the to-review count badge (`b.ct`, prototype quick actions).
  - **Sidebar:** `/clips` badge "{n} clips to review".
  - **Realtime:** `clipsChanged` invalidates `["clips"]`. When the preference is on, it shows the toast "New clip" with body "{title} · clipped by {creatorName}" (or "{added} new clips" when added > 1) and a link to `/clips?status=processing`.

- [ ] **Step 1:** Write the failing tests:
  - `recent clips shows the four newest published clips`
  - `Review clips quick action shows the count`
  - `the sidebar counts clips to review`
  - `a pushed new clip shows a toast when the preference is on and stays quiet when it is off`
- [ ] **Step 2:** Run them. Expected: FAIL.
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** Run the whole web suite, lint and tsc. Expected: PASS.
- [ ] **Step 5:** Commit `feat(web): recent clips on the Overview, clips-to-review badges and a toast for new clips`.

### Task 7: Visual check, documentation and exit

**Files:**
- Create: `web/e2e/clips-fixture.ts` (the prototype's clip sample data mapped to `ClipPage`)
- Modify: `web/e2e/visual.spec.ts` (Content & Clips at 1440 / 900 / 390 px against `#clips`). The prototype's likes and engagement are masked as D5 differences, in the same way as `data-added`.
- Modify: `docs/api.md` §7 (sort `fast`, `to-review`, facets, share deferred), `docs/database.md` §3.4 (`views_first_24h`, `game_name`, `video_id`; no `like_count`), `README.md` ("Clips" section: sync cadence, Sync from Twitch, what archiving a highlight does), `docs/development-roadmap.md` (Phase 5 item 6 now says "by day (D28)" instead of "by start time")

- [ ] **Step 1:** Add the visual test and run `npx playwright test`. Expected: the new comparisons pass within the agreed tolerance, and the existing 9 still pass.
- [ ] **Step 2:** Update the docs and run the full checks: `make lint`, `make test`, `npm run build`.
- [ ] **Step 3:** Commit `docs: clips API, schema and README; roadmap D28 wording`, push and open the PR "Phase 6: Content & Clips". Wait for green CI.
- [ ] **Step 4:** Exit check, which needs the owner: make a clip on the channel and confirm it appears in the hub within 5 minutes as Processing, with the toast. Stop for review; do not merge.
