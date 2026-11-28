# ADR-001: Modular monolith with in-process background services

Status: accepted · 28 Nov 2026

## Context

Two to five users and one channel. Throughput is tiny; live events must reach the browser quickly.

## Decision

One ASP.NET Core host serves the REST API and SignalR and runs all background services (EventSub listener, viewer poller, clip sync, Discord bot, Quartz jobs, outbox processor). One PostgreSQL database. Module boundaries (Streams, Clips, Community, Discord, Sessions, Analytics, Integrations, Identity) are kept in code. Confirmed by decision D22: no separate Worker Service and no desktop app in v1.

## Consequences

Simple to run and deploy, no message broker or Redis. Pushing a live event to the browser is an in-process call. If background services are split into a Worker host later, SignalR needs a backplane (PostgreSQL LISTEN/NOTIFY or Redis).
