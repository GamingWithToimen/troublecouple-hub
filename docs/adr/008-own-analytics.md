# ADR-008: Own analytics from per-minute polling

Status: accepted · 28 Nov 2026

## Context

Twitch has no historical viewer API and no retention, watch-time or audience-online data (decision D9).

## Decision

While live, poll Helix `Get Streams` every minute and store `stream_viewer_samples`; compute `stream_stats` when a stream ends and take daily snapshots. Retention becomes "Audience over the stream", average watch time is dropped, and the heatmap shows average viewers by start time.

## Consequences

Analytics starts empty on day one and fills as streams happen. A CSV import of past stream summaries can fill history later (B11).
