# ADR-011: Outbox processor as a hosted service (Phase 4)

Status: accepted, 28 Nov 2026

## Context

ADR-003 says every platform write is saved as an `outbox_messages` row in the same transaction as the change. Phase 4 is the first phase that writes to Twitch (schedule segments, token revocation). `architecture.md` lists Quartz.NET for jobs.

## Decision

- **A `BackgroundService` (`OutboxWorker`) instead of Quartz for now.** It runs every 5 seconds and keeps going while there is a backlog. Quartz arrives when there are calendar-style jobs (rollups, reminders), so no dependency is added before it is needed.
- **Claiming:** `UPDATE … WHERE id IN (SELECT … FOR UPDATE SKIP LOCKED LIMIT 10) RETURNING id`. A claimed row gets a 5-minute lease in `next_attempt_at`, so a crash only delays a message and two API instances never send the same one.
- **Outcomes:**
  - Success: the row becomes `succeeded`.
  - Twitch refused the request (4xx): the row becomes `failed` at once. The stream shows the reason ("Twitch sync failed: …") and a Retry button.
  - Transient errors (5xx, 429, timeouts, Twitch not connected): retried with backoff 1 min, 5 min, 15 min and 1 h, then `failed` (integrations.md §5).
- **Idempotent handlers:** the upsert handler always sends the stream's current data. It creates the segment when there is no id yet, and creates it again if Twitch lost it (404). Only one pending upsert per stream is kept.
- **Undo (D16):**
  - Delete stream and Disconnect Twitch change the hub at once. Their Twitch call is an outbox row with `next_attempt_at = now + 7 s`.
  - Undo within that window removes the row, so Twitch never hears about it.
  - A restore after the window re-creates the segment.
- **Reads stay outside the outbox.** They use the typed Helix client with the standard resilience handler (retries for GET only).

## Consequences

- "Twitch is down" never loses a change. The stream shows "Waiting to sync" until delivery.
- Tests drive `OutboxProcessor.RunOnceAsync` directly (`Outbox:Enabled=false`), with a fake clock and a stubbed Twitch.
- When Quartz is introduced, the worker can become a Quartz job without changing the processor.
