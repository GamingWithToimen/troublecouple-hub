# ADR-002: Twitch EventSub over WebSocket

Status: accepted · 28 Nov 2026

## Context

The hub needs Twitch events (online/offline, follows, subs, raids, AutoMod holds). Webhooks need a public HTTPS endpoint.

## Decision

Use the EventSub WebSocket transport with the broadcaster token, behind an `ITwitchEventSource` interface.

## Consequences

No public endpoint or tunnel needed in development or on a home server. Only one process may own the connection, and missed events are not replayed, so the service reconciles through Helix after every reconnect. Switching to webhooks later only changes the implementation behind the interface.
