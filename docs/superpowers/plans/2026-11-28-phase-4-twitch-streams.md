# Phase 4: Twitch connection and Stream Management, implementation plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Streams planned in the hub appear on the real Twitch schedule. Edits, cancels and deletes follow. A Twitch outage keeps the change and retries.

**Architecture:**
- A thin typed Twitch client in `TroubleCouple.Integrations.Twitch`, behind interfaces in Application.
- Stream rules live in the Domain (state machine and validation).
- Every Twitch write is an `outbox_messages` row in the same transaction as the stream change (ADR-003). A `BackgroundService` delivers the rows with backoff.
- The frontend ports the prototype's Stream Management page 1:1.

**Tech Stack:**
- .NET 10, EF Core 10 / PostgreSQL 17.
- `Microsoft.Extensions.Http.Resilience`: the only new package.
- React 19, TanStack Query.

**Spec:**
- `docs/development-roadmap.md` Phase 4
- `docs/api.md` §6 and §12
- `docs/database.md` §3.2–3.3
- `docs/integrations.md` §1.4, §1.5 and §5
- decisions D8, D10, D16 and D24 in `docs/open-decisions.md`
- prototype `troublecouple-hub-design/app.js`: `P.streams`, `calendar`, `streamDetail`, `streamForm`, `twitchBanner`

## Global Constraints

- The schedule is written to Twitch with the time zone `Europe/Amsterdam` and `is_recurring=false`. Title ≤ 140. The hub allows a duration of 60–720 minutes (Twitch accepts 30–1380).
- Description (≤ 300) and tags (≤ 10, each ≤ 25 characters) stay hub-only (D8). Drafts never call Twitch.
- Delete and Disconnect (D16): the hub change happens immediately. The Twitch call waits until the 7-second Undo window has passed. Restore within that window cancels the Twitch call.
- Outbox backoff: 1 min, 5 min, 15 min, 1 h, then `failed`. "Sync now" retries immediately.
- No tokens in logs. All Twitch calls go through the outbox or the typed client, never from the frontend.
- No new dependency except `Microsoft.Extensions.Http.Resilience`. Twitch tests use a hand-written fake `HttpMessageHandler`. WireMock is not needed for ~6 endpoints.
- Gaming sessions do not exist yet (Phase 9). `GET /api/streams` returns `sessions: []`.
- Discord posts belong to Phase 7. `postDiscordAlert` is stored only; the detail panel shows the prototype text.
- Copy comes verbatim from the prototype, for example "Give the stream a title so viewers know what to expect", "Pick a time in the future", "Stream published", "Stream deleted".

## Review Focus

1. **Expired access token** while delivering an outbox message. Expected: refresh once with the refresh token and retry. If refreshing fails, the integration goes to `error`, the message stays pending, and the banner appears. *Test in Task 1:* `Expired_token_is_refreshed_once_and_the_call_retried`.
2. **Editing a stream whose create has not reached Twitch yet** (no `twitch_segment_id`). Expected: the upsert creates the segment, so there is never a PATCH without an id. *Test in Task 5:* `Upsert_without_segment_id_creates_and_stores_the_id`.
3. **Two tabs edit the same stream.** Expected: the second save gets 412, and the form says the stream changed. *Test in Task 6:* `Stale_etag_is_rejected_with_412`.
4. **A stream at 20:00 Amsterdam time in winter versus summer** (DST). Expected: the form sends local date and time. The server stores UTC using the workspace time zone, and the calendar shows Amsterdam time. *Test in Task 4:* `Local_time_converts_with_daylight_saving`.
5. **Twitch rejects a segment with 400** (for example an invalid category). Expected: no endless retry. The message goes to `failed` with Twitch's message, and the stream shows `syncStatus=failed`. *Test in Task 5:* `Client_errors_fail_immediately_without_backoff`.

---

### Task 1: Twitch client and tokens

**Files:**
- Create in `server/src/TroubleCouple.Integrations.Twitch/`:
  - `TwitchApi.cs`
  - `TwitchTokenStore.cs`
  - `TwitchOptions.cs`
  - `DependencyInjection.cs`
- Create in `server/src/TroubleCouple.Application/Abstractions/`: `ITwitchApi.cs`, `ITwitchTokens.cs`
- Test: `server/tests/TroubleCouple.Infrastructure.Tests/Twitch/TwitchApiTests.cs`, with a fake handler in `FakeHttp.cs`

**Interfaces (produces):**
- `ITwitchApi`:
  - `Task<IReadOnlyList<TwitchCategory>> SearchCategoriesAsync(string query, CancellationToken)`
  - `Task<string> CreateSegmentAsync(TwitchSegment s, CancellationToken)` returns the segment id.
  - `Task UpdateSegmentAsync(string id, TwitchSegment s, CancellationToken)`
  - `Task CancelSegmentAsync(string id, CancellationToken)`
  - `Task DeleteSegmentAsync(string id, CancellationToken)`
  - `Task<TokenValidation> ValidateAsync(CancellationToken)`
  - `Task RevokeAsync(CancellationToken)`
- Records:
  - `TwitchCategory(string Id, string Name, string BoxArtUrl)`
  - `TwitchSegment(DateTimeOffset StartsAt, int DurationMin, string Title, string? CategoryId)`
  - `TokenValidation(bool Valid, IReadOnlyList<string> Scopes, DateTimeOffset? ExpiresAt)`
- `TwitchApiException(int Status, string Message)`. `IsTransient` is true for 5xx, 429 and timeouts.
- `ITwitchTokens`:
  - `Task<TwitchCredentials> GetAsync(CancellationToken)` returns broadcaster id and access token. It throws `TwitchNotConnectedException`.
  - `Task<TwitchCredentials> RefreshAsync(CancellationToken)` refreshes, stores encrypted and returns the new credentials. When the refresh fails it sets the integration to `error` (code `token_invalid`, message "Twitch sign-in expired") and throws `TwitchNotConnectedException`.

- [ ] Tests, all through `FakeHttp`:
  - `Search_maps_box_art_to_the_285x380_size`
  - `Create_segment_posts_start_time_timezone_duration_title_category_and_returns_id`. It asserts the JSON body `start_time` (RFC 3339 UTC), `timezone`="Europe/Amsterdam", `is_recurring`=false and the headers `Client-Id` and `Authorization: Bearer`.
  - `Expired_token_is_refreshed_once_and_the_call_retried` (401 → refresh → 200)
  - `Second_401_after_refresh_marks_error`
  - `Client_error_throws_non_transient_with_twitch_message`
- [ ] Implement:
  - The base address is `https://api.twitch.tv/helix/`; tokens come from `https://id.twitch.tv/oauth2/`.
  - `AddStandardResilienceHandler`, with retries for GET calls only. Writes are retried by the outbox.
- [ ] Run the tests, then commit.

### Task 2: Integration status, reconnect, disconnect and hourly validation

**Files:**
- Create:
  - `Application/Integrations/TwitchIntegrationService.cs`
  - `Infrastructure/Jobs/TwitchTokenValidationJob.cs` (a `BackgroundService` that runs every hour)
- Modify:
  - `Api/Controllers/TeamController.cs` (split out `IntegrationsController`)
  - `Application/Integrations/IntegrationsService.cs`
- Web:
  - `features/settings/IntegrationCard.tsx`
  - `features/settings/SettingsPage.tsx`
  - shell pills in `components/layout/Sidebar.tsx`
  - new `components/feedback/TwitchBanner.tsx`

**Interfaces:**
- Endpoints, all behind the policy `integrations.manage`:
  - `GET /api/integrations/twitch/connect?returnUrl` → Twitch challenge (same handler as sign-in)
  - `POST /api/integrations/twitch/sync` → validate now
  - `DELETE /api/integrations/twitch` → state `disconnected` now; revocation through the outbox `twitch.token.revoke` with `next_attempt_at = now + 7 s`
  - `POST /api/integrations/twitch/restore` → if the revoke is still pending, delete it and set `connected` again
- `IntegrationDto` gains `LastSyncAt`. The card shows "Synced {relative}" only when a value exists.

- [ ] Tests:
  - `Disconnect_is_immediate_and_revocation_waits_for_undo`
  - `Restore_within_window_cancels_revocation`
  - `Validation_failure_sets_error_with_reason`
  - Web:
    - Sync now calls the API and toasts.
    - Disconnect toasts with Undo, and Undo calls restore.
    - The banner shows on Stream Management when Twitch is not `connected`, using the prototype copy and "Reconnect Twitch".
- [ ] Implement, run the tests, commit.

### Task 3: Categories

**Files:**
- Create:
  - `Domain/Streams/Category.cs`
  - `Infrastructure/Persistence/Configurations/StreamConfiguration.cs` (categories and streams)
  - `Application/Streams/CategoryService.cs`
  - `Api/Controllers/CategoriesController.cs`
- Migration: `Phase4Streams`, written once for Tasks 3–5.

**Interfaces:** `GET /api/categories?q=` → `CategoryDto(Guid Id, string TwitchId, string Name, string BoxArtUrl)[]`.
- With an empty `q`: the 8 most recently used categories (B8, "favourites pinned").
- With a `q`: Twitch search. Results are upserted into `categories` and cached in memory for 10 minutes per query.

- [ ] Tests:
  - `Search_upserts_and_returns_twitch_results`
  - `Empty_query_returns_recently_used_first`
  - `Twitch_down_falls_back_to_known_categories_matching_the_query`
- [ ] Implement, run the tests, commit.

### Task 4: Streams domain

**Files:**
- Create: `Domain/Streams/Stream.cs` and `StreamStatus.cs`
- Test: `tests/TroubleCouple.Domain.Tests/Streams/StreamTests.cs`

**Interfaces:**
- `Stream.Create(title, categoryId, startsAt, durationMin, status (draft|scheduled), description, tags, postDiscordAlert, byUserId, now)`
- Methods:
  - `Update(...)`, with the same rules
  - `Publish(now)`
  - `Cancel(reason, now)`
  - `Delete(now)` sets `DeletedAt`
  - `Restore(now)`, allowed within 24 h
  - `MarkSync(SyncStatus)`
  - `SetSegment(string id)`
- Properties:
  - `NeedsTwitch => Status is scheduled or cancelled with a segment`
- Validation:
  - Each rule throws `DomainValidationException(field, message)` with the prototype copy:
    - title 1–140 ("Give the stream a title so viewers know what to expect")
    - starts in the future for scheduled and draft ("Pick a time in the future")
    - duration 60–720
    - description ≤ 300
    - tags ≤ 10, unique, each ≤ 25
  - Ended and live streams cannot be edited.
- `WorkspaceTime.ToUtc(DateOnly, TimeOnly, string timeZone)` lives in the Domain.

- [ ] Tests:
  - state transitions (draft → scheduled, scheduled → cancelled, ended is immutable)
  - each validation rule
  - `Local_time_converts_with_daylight_saving`: 20:00 on 15 Jan is 19:00Z, and 20:00 on 15 Jul is 18:00Z
- [ ] Implement, run the tests, commit.

### Task 5: Outbox and Twitch schedule sync

**Files:**
- Create:
  - `Domain/Outbox/OutboxMessage.cs`
  - `Application/Abstractions/IOutbox.cs`
  - `Infrastructure/Outbox/OutboxProcessor.cs` (`BackgroundService`, claims rows with `FOR UPDATE SKIP LOCKED`, batch of 10, polls every 5 s)
  - `Application/Streams/TwitchScheduleHandler.cs`
- Message types:
  - `twitch.schedule.upsert` `{streamId}`
  - `twitch.schedule.cancel` `{streamId}`
  - `twitch.schedule.delete` `{segmentId, streamId}`
  - `twitch.token.revoke` `{}`

**Interfaces:**
- `IOutboxHandler`:
  - `string Type`
  - `Task HandleAsync(OutboxMessage m, CancellationToken)`
- Processor behaviour:
  - Success: `succeeded`, and the stream sync status becomes `synced`.
  - `TwitchApiException { IsTransient: false }`: `failed` at once, and the stream becomes `failed`.
  - Transient error or `TwitchNotConnectedException`: `attempts++`, and `next_attempt_at` follows the backoff; after the 4th retry the message is `failed`.
- The processor has an `internal Task<int> RunOnceAsync(CancellationToken)` that tests call. The hosted loop is disabled in tests with `Outbox:Enabled=false`.

- [ ] Tests (integration, with a real database and a fake `ITwitchApi`):
  - `Upsert_without_segment_id_creates_and_stores_the_id`
  - `Upsert_with_segment_id_updates`
  - `Transient_failure_backs_off_1_5_15_60_then_fails`
  - `Client_errors_fail_immediately_without_backoff`
  - `Delete_waits_seven_seconds_and_restore_cancels_it`
  - `Two_processors_never_claim_the_same_row`
- [ ] Implement, run the tests, commit.

### Task 6: Streams API

**Files:**
- Create: `Application/Streams/StreamService.cs` and `StreamDtos.cs`, `Api/Controllers/StreamsController.cs`
- Test: `tests/TroubleCouple.Api.IntegrationTests/StreamsEndpointsTests.cs`

**Interfaces:**
- Endpoints follow `docs/api.md` §6.
- `StreamDto` follows that section; `stats` stays null until Phase 5. The ETag is the `xmin` value, sent in the `ETag` header and in the `etag` field.
- Requests send `date` (yyyy-mm-dd) and `time` (HH:mm) in workspace time, not UTC.
- Policies: `streams.read` and `streams.write`.
- Creating a scheduled stream and publishing a draft enqueue an upsert. Editing a stream that has a segment, or is scheduled, enqueues an upsert. Cancel enqueues a cancel only when a segment exists.
- Delete sets `DeletedAt` and enqueues a delete with a 7-second delay. Restore within 24 h clears it; when the delete was already sent, restore enqueues a new upsert.

- [ ] Tests:
  - `Create_scheduled_enqueues_upsert_and_returns_pending_sync`
  - `Create_draft_never_touches_twitch`
  - `Validation_errors_use_field_names_and_prototype_copy`
  - `Stale_etag_is_rejected_with_412`
  - `Calendar_range_returns_streams_and_empty_sessions`
  - `Upcoming_excludes_past_and_deleted`
  - `Cancel_keeps_reason`
  - `Delete_then_restore`
  - `Read_requires_session`
- [ ] Implement, run the tests, commit.

### Task 7: Stream Management page

**Files:**
- Web `features/streams/`:
  - `api.ts`
  - `StreamsPage.tsx`
  - `Calendar.tsx`
  - `StreamDetail.tsx`
  - `UpcomingTable.tsx`
  - `PastTable.tsx`
  - `StreamFormModal.tsx`
  - `TagInput.tsx`
  - `CategorySelect.tsx` (async search with recent categories on top)
  - `format.ts` (Amsterdam formatting via `Intl.DateTimeFormat` with `timeZone`)
- Tests: `StreamsPage.test.tsx`, `StreamFormModal.test.tsx`

**Interfaces:** the page consumes Task 6's endpoints. The `?view=list` URL parameter switches views. Selection lives in `?stream=` so the detail panel can be linked.

- [ ] Tests (stubbed API):
  - The calendar shows the month with stream chips coloured by status, and Today, Previous and Next work.
  - Clicking an empty future day opens the form prefilled with that date.
  - The detail panel shows actions per status (Edit, Duplicate and Publish for drafts; Reschedule for cancelled; View analytics and Duplicate for ended).
  - The form shows the prototype errors.
  - Publish toasts "Stream published".
  - Delete needs "Click again to delete" and then shows an Undo toast that calls restore.
  - A stale etag shows "This stream changed in another tab. Reload to see the latest version".
  - The sync status shows on the detail panel ("Synced to Twitch", "Waiting to sync", "Twitch sync failed" with Retry).
  - The Twitch banner shows when not connected.
- [ ] Visual check: add `/streams` with the API stubbed in Playwright (`e2e/compare.ts`) against the prototype `#streams`, with sample data hidden. Target ≤ 2 %.
- [ ] Implement, run the tests, commit.

### Task 8: Overview console, sidebar next stream and draft badge

**Files:** web `features/overview/OverviewPage.tsx`, `components/layout/Sidebar.tsx`, plus a new `features/streams/useNextStream.ts`.

- [ ] Tests:
  - The Overview shows the next scheduled stream with a countdown and "Edit stream".
  - The sidebar card shows the next stream.
  - The Stream Management nav item shows the number of future drafts (prototype `counts()`).
  - With no streams, the empty states show "Schedule stream".
- [ ] Implement, run the tests, commit.

### Task 9: Documentation and exit check

- [ ] Write `docs/adr/011-outbox-processor.md`: a `BackgroundService` instead of Quartz for now, the backoff and the D16 delay.
- [ ] README: how to watch the outbox (`outbox_messages`) and retry with Sync now.
- [ ] Exit check against the real channel (troublecouple2418, Affiliate), **only with the owner's go-ahead**:
  1. Create a test stream in 2 days.
  2. Check it on Twitch.
  3. Edit it and check again.
  4. Delete it and check it is gone.
  5. Stop the network to Twitch (`docker network disconnect`) during an edit; it should stay `pending` and sync after reconnecting.
- [ ] Push, open the PR, wait for CI, stop for review.
