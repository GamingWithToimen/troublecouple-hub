# ADR-016: Notifications and search (Phase 10)

Status: accepted, 2 Dec 2026

## Context

Phase 10 delivers the notification matrix that Settings has stored since Phase 3: the bell, Discord DMs and a weekly report, plus global search and the keyboard shortcuts (development-roadmap.md Phase 10). The hub has one shared account (D2c) without a Discord user, EventSub redelivers messages, and the jobs run every minute and after restarts.

## Decision

- **One way in.** `NotificationService.RaiseAsync` reads the matrix and adds the notification and its DMs to the caller's unit of work. A rolled back change never notifies.
- **A dedupe key per cause**, unique per user. A row also exists when only the DM cell is on (`in_app` false), so the key covers both channels.
- **Pushed after the commit.** A save interceptor sends the `notification` message once the row is stored, after the transaction when there is one.
- **Attention from stored states.** The minute job reads integrations in error and outbox messages that gave up in the last hour, at most once a day per cause. A failed notification DM never counts, so it cannot raise another DM.
- **DMs go through the outbox** (`discord.notification.dm`) to at most two chosen server members (D33). Quiet hours drop them, except `integration_attention`, which waits. At most 5 notifications of one type become DMs per 10 minutes. Viewer names are escaped.
- **Weekly report** (D34) any time on Monday from 09:00 workspace time, once.
- **Search** runs one bounded `LIKE` query per source and skips sources the user may not read. Pages are matched in the browser.

## Consequences

- An integration problem reaches the bell up to a minute later and repeats daily until it is solved.
- A DM dropped in quiet hours is only in the bell. With the in-app cell off it is gone.
