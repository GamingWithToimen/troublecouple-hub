# ADR-012: Live data pipeline (Phase 5)

Status: accepted, 28 Nov 2026

## Context

Phase 5 needs the hub to know when the channel is live, how many people watch, and what a stream achieved. Twitch keeps no viewer history and has no retention or start-time data in its API (D9), so the hub has to measure while it happens. ADR-002 chose the EventSub WebSocket over webhooks. `architecture.md` lists Quartz.NET for jobs, and ADR-011 deferred it until it is needed.

## Decision

- **`TwitchEventSubService` (hosted service)** keeps one EventSub WebSocket open with the broadcaster token. It subscribes to `stream.online`, `stream.offline`, `channel.update`, `channel.follow` and `channel.chat.message`.
  - The keepalive timeout comes from the welcome message; silence beyond it means a new connection.
  - On `session_reconnect` it connects to the new URL before the old socket closes.
  - Message ids are remembered for 10 minutes, so redeliveries are ignored.
  - After every new session it **reconciles** with `Get Streams`. An API restart during a stream re-attaches to the same `live` stream (same `twitch_stream_id`) instead of creating a second one.
- **`LiveTracker` (singleton, in memory)** holds the live state and the counters of the current minute: chat messages and follows. Chat content is never stored, only counts.
- **`LivePoller` (hosted service)** writes one `viewer_samples` row per minute while live. It also pushes `liveStats` over SignalR, which drives the Overview console and the sidebar.
- **Stream end:** `stream.offline` computes `stream_stats` from the samples. A stream without samples gets zeros, never a division by zero.
- **Go-live matching (D10):** a scheduled stream planned between 60 minutes before and 120 minutes after the start becomes `live`. Otherwise an unplanned `live` stream is created.
- **`DailySnapshotJob` (hosted service)** writes `channel_daily_stats` at 00:05 Amsterdam time.
- **Still no Quartz.** Three `BackgroundService`s with `PeriodicTimer`/`Task.Delay` and a `TimeProvider` cover it. `Jobs:Enabled=false` turns them all off for tests, which drive the handlers directly.
- **Realtime stays a hint (architecture.md §7):** SignalR messages invalidate TanStack Query caches. Only `liveStats` carries data, because it changes every minute. REST remains the source of truth.
- **History before the hub (D27, D28):** "Import from Twitch" (last 7 days of VODs) and the Creator Dashboard CSV by day fill in the past. Streams created from the CSV have no known start time and stay out of the start-time heatmap.

## Consequences

- One API instance owns the socket and the tracker. Running two instances would need a leader election; this is acceptable for a private hub (D1, ADR-001).
- A crash loses at most the current minute's counters. Samples already written stay, and reconciliation resumes the stream.
- Analytics only start when the hub is running. The empty states say so, and the CSV import covers the time before.
- When calendar-style jobs arrive (rollups, reminders), the snapshot job can move to Quartz without changing what it computes.
