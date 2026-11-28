# Phase 5: Live data and Analytics, implementation plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** after one real stream, the Overview and Analytics show its numbers, and going live updates the console within a minute without a reload.

**Architecture:**
- **EventSub:** a hosted `TwitchEventSubService` keeps the EventSub WebSocket open, subscribes with the broadcaster token and reconciles with `Get Streams` after every (re)connect.
- **LiveTracker:** an in-memory singleton that holds the live state and the per-minute counters.
- **LivePoller:** a hosted service that writes one viewer sample per minute while live.
- **Stream end:** `stream.offline` computes `stream_stats`.
- **Daily snapshot:** a job at 00:05 Amsterdam writes `channel_daily_stats`.
- **Realtime:** SignalR `/hubs/live` pushes changes. The client turns them into TanStack Query invalidations, so REST stays the only data source (architecture.md §7).
- **Analytics:** the API computes chart-ready series from samples, stats and snapshots.
- **Frontend charts:** the prototype's SVG chart code is ported (ADR-007).

**Tech Stack:**
- Existing: .NET 10, EF Core, PostgreSQL, React.
- New dependency: `@microsoft/signalr` on the client. SignalR on the server is part of ASP.NET Core.

**Spec:**
- `docs/development-roadmap.md` Phase 5
- `docs/integrations.md` §1.3–1.4
- `docs/database.md` §3.3
- `docs/api.md` §11 and §13
- `docs/architecture.md` §7
- decisions D9, D10, D27
- prototype: `P.analytics`, overview console, `rangeData`, chart functions in `app.js`

## Global Constraints

- **D9:** retention becomes "Audience over the stream" (concurrent viewers as % of peak; last stream vs the 30-day average). The average watch time tile is removed. The heatmap becomes "Average viewers by start time", from the hub's own streams.
- **Ranges:** `7d | 30d | 90d | 12m`, each compared with the equal period before it. Days are in Amsterdam time.
- **Empty charts:** all charts start empty. Twitch has no viewer history from before the hub, and the empty states say so.
- **Chat:** message content is never stored; only counts per minute.
- **EventSub:**
  - The keepalive timeout comes from the welcome message.
  - On `session_reconnect`, connect to the new URL before closing the old one.
  - Duplicate message ids are ignored (kept in memory for 10 minutes).
- **Go-live matching (D10):** a scheduled stream planned between 60 minutes before and 120 minutes after the start. Otherwise a new `live` stream ("unplanned").
- **New dependencies:** none on the server. On the client only `@microsoft/signalr`.
- **CSV import (D27):** the Twitch Creator Dashboard "Stream Summary" export. Columns are matched by header name and unknown columns are ignored. Rows match an existing stream by start time (±2 h), otherwise they become an ended stream with stats. The upload is at most 1 MB.

## Review Focus

1. **The API restarts in the middle of a stream.** Expected: reconciliation sees the channel is live, re-attaches to the existing `live` stream (same `twitch_stream_id`) and continues sampling, without creating a second stream. *Test in Task 3:* `Restart_during_a_stream_resumes_the_same_stream`.
2. **The same `stream.online` arrives twice** (EventSub redelivery). Expected: one stream. *Test in Task 3:* `Duplicate_notifications_are_ignored`.
3. **A stream with no samples ends** (offline within a minute). Expected: stats with avg/peak 0, and no crash or division by zero. *Test in Task 4:* `A_stream_without_samples_gets_zero_stats`.
4. **A range with no streams at all.** Expected: the summary returns zeros and nulls, and the page shows empty states rather than NaN. *Test in Task 6:* `Empty_range_returns_zeros_and_empty_series`.
5. **A CSV with an unexpected layout** (another language or missing columns). Expected: a clear 400 that names the missing columns, and nothing imported. *Test in Task 9:* `Csv_without_required_columns_is_rejected_with_their_names`.

---

### Task 1: Schema and domain for samples, stats and snapshots
- `Domain/Streams/ViewerSample.cs` with PK (stream_id, sampled_at).
- `StreamStats`, 1:1 with a stream:
  - fields: avg, peak, followersGained, chatMessages, minutesLive, computedAt
  - `static StreamStats Compute(Guid streamId, IReadOnlyList<ViewerSample>, int followers, DateTimeOffset now)`
- `Domain/Analytics/ChannelDailyStats.cs` with PK date.
- Migration `LiveAndAnalytics`.
- Domain tests: Compute (avg/peak, empty samples).

### Task 2: Twitch client additions
- `ITwitchApi`:
  - `GetLiveStreamAsync()` → `TwitchLiveStream?` (id, title, game id/name, startedAt, viewerCount)
  - `GetFollowerTotalAsync()` and `GetSubscriberTotalAsync()`
  - `CreateEventSubSubscriptionAsync(type, version, condition, sessionId)`
  - `GetCategoryAsync(id)`
- Fake-HTTP tests for each.

### Task 3: EventSub service and live tracking
- Infrastructure:
  - `Twitch/EventSubConnection.cs`: a WebSocket abstraction, so tests can feed messages.
  - `Twitch/TwitchEventSubService.cs`: the hosted service.
- Application:
  - `Live/LiveTracker.cs`: singleton live state and counters.
  - `Live/LiveStreamService.cs`:
    - `OnlineAsync(twitchStreamId, startedAt, title, categoryTwitchId)`: match a planned stream (D10) or create a `live` one.
    - `OfflineAsync()`: end the stream and compute stats.
    - `ReconcileAsync()`
  - Domain `Broadcast.GoLive(...)` and `Broadcast.CreateUnplanned(...)`.
- Subscriptions: stream.online, stream.offline, channel.update, channel.follow (v2), channel.chat.message.
- Tests (with messages fed to the service):
  - online matches a plan
  - unplanned online
  - `Duplicate_notifications_are_ignored`
  - `Restart_during_a_stream_resumes_the_same_stream`
  - follow and chat counters
  - offline computes stats

### Task 4: Live poller and daily snapshots
- `Infrastructure/Jobs/LivePoller.cs`: every 60 s while live, Get Streams → sample (viewers, chat count this minute, category) → SignalR `liveStats`.
- `Jobs/DailySnapshotJob.cs`: at 00:05 Amsterdam, write follower and subscriber totals, followers gained and minutes streamed.
- Both expose `RunOnceAsync` for tests.
- Tests:
  - a sample per run with the chat count reset
  - `A_stream_without_samples_gets_zero_stats`
  - the snapshot computes followers gained from the previous day

### Task 5: SignalR hub and client
- `Api/Hubs/LiveHub.cs`: cookie auth, `[Authorize]`.
- `ILiveNotifier`, implemented with `IHubContext`, sends:
  - `liveStatusChanged`
  - `liveStats`
  - `syncStatusChanged` (the outbox calls it after delivery, so the 3 s polling from Phase 4 stops being the main path)
  - `integrationStatusChanged`
- Vite proxy: `/hubs` with ws (already configured).
- Web:
  - `lib/realtime.ts`: connection with automatic reconnect; messages turn into query invalidations.
  - `useLive()` hook for the console.
- Tests: an integration test that a signed-in client connects and receives `liveStatusChanged`; unit tests for the realtime mapping.

### Task 6: Analytics API
- `Application/Analytics/AnalyticsService.cs` with endpoints per api.md §11:
  - summary (avg, peak, followersGained, hoursStreamed + previous period + sparklines)
  - streams (`last=10` or range)
  - retention ("audience over the stream": last stream vs 30-day average, in 15-minute steps)
  - categories (top 6)
  - growth (12 months of follower snapshots; Discord members null until Phase 7)
  - best-streams
  - audience-heatmap (7 × 8: average viewers by weekday × start-hour bucket)
  - export (CSV)
- Tests with seeded streams, stats and samples:
  - range comparison
  - `Empty_range_returns_zeros_and_empty_series`
  - heatmap buckets
  - CSV header and rows

### Task 7: Charts and the Analytics page
- Port the prototype chart renderer (LineChart, Sparkline, BarList, Heatmap, KpiTile) into `components/charts/` as React components, with the same SVG output.
- `features/analytics/AnalyticsPage.tsx`:
  - range switch with shimmer
  - KPI tiles with deltas
  - viewers chart
  - "Audience over the stream"
  - categories
  - growth
  - best streams table
  - heatmap
  - Copy CSV and Export
- Tests: render from stubbed API, the range switch and empty states.
- Visual check against the prototype `#analytics` with the stubbed API.

### Task 8: Overview live console, KPIs and LIVE badge
- Overview:
  - 7-day KPIs from the summary and the 10-stream viewer chart.
  - While live, the console shows viewers, chat/min and new follows, updated by `liveStats`.
- Sidebar: LIVE badge on Overview and a live next-card.
- Stream detail for ended streams: avg, peak and followers.
- Tests for each.

### Task 9: CSV import of past stream stats (D27)
- `POST /api/streams/import-csv` (multipart, ≤ 1 MB). It parses the Creator Dashboard "Stream Summary" CSV (Start Time, Duration, Average Viewers, Peak Viewers, Followers, Chat Messages, Title, Category when present).
- Matching: within ±2 h it updates the stream and its stats; otherwise it creates an ended stream with stats.
- UI: an "Import CSV" button next to "Import from Twitch".
- Tests:
  - happy path
  - re-import is idempotent
  - `Csv_without_required_columns_is_rejected_with_their_names`
  - a file that is too large

### Task 10: Documentation and exit
- ADR-012: live data pipeline (EventSub + poller + tracker, no Quartz yet).
- README: how to see live data locally (Twitch CLI is optional).
- Exit: during the next real stream, the console updates within a minute; after the stream, Overview and Analytics show its numbers. This needs a real stream by the owner.
- PR, CI, stop for review.
