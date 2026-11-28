# ADR-003: Transactional outbox for every platform write

Status: accepted · 28 Nov 2026

## Context

Twitch and Discord can be slow or down. The prototype promises "Your changes are kept, try again".

## Decision

Every change that must reach Twitch or Discord is saved in the same transaction as an `outbox_messages` row. An outbox processor delivers it with retries and exponential backoff and records the result.

## Consequences

No change is lost during an outage, and the UI can show the sync status per item. Writes to platforms become eventually consistent; the API returns `syncStatus: pending` and SignalR reports the result.
