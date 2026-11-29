# ADR-013: TC Bot, the Discord integration (Phase 7)

Status: accepted, 29 Nov 2026

## Context

Phase 7 connects the TroubleCouple Clubhouse server: stats, channels, roles, go-live alerts, announcements, a clip feed and moderation tools (integrations.md §2). `architecture.md` names Discord.Net. The hub already has a tested pattern for Twitch: a thin hand-written REST client behind an interface, an HTTP stub in the integration tests, and the outbox for every write (ADR-003, ADR-011).

## Decision

- **Gateway through Discord.Net, REST by hand.** `DiscordGateway` (Discord.Net `DiscordSocketClient`) only turns gateway events into small hub events (`MessageSeen`, `MemberJoined`, `MemberLeft`, `VoiceCountChanged`, `AutoModBlocked`). Every REST call goes through `DiscordApi`, so the same HTTP stub that answers for Twitch answers for discord.com in tests, and the gateway is replaced by a fake.
- **Intents** as integrations.md §2.3; never the presence intent. "Online now" is the guild's approximate presence count, refreshed every 5 minutes.
- **One hosted service, `DiscordJobs`:** runs the gateway while Discord is connected and `Discord__BotToken` is set, flushes counters every minute and refreshes the server every 5 minutes. A failing chore is logged and retried; it never stops the API host. "Restart bot" goes through the same lock.
- **Writes go through the outbox:** `discord.message.post` (go-live, raid, clip feed and share, test, welcome, raid lock notice), `discord.announcement.post`, `discord.schedule.refresh`, `discord.moderation.apply`, `discord.leave`. A 429 is postponed by `retry_after` without using up an attempt; 401 / 403 "Missing Access" turns the integration amber; other 4xx fail at once.
- **Privacy (D17):** message text is held in memory for the last 5 messages only. The database keeps counts per channel per day. The caps filter logs who and where, never what.
- **Connect flow:** three browser redirects; the OAuth state and the user's short-lived token live in a data-protected cookie and are never stored. The bot token lives in configuration only.
- **The go-live alert is sent once per broadcast** (dedupe on the outbox aggregate), and `allowed_mentions` is always explicit, so a template can never ping anyone the mention setting did not choose.

## Consequences

- Tests cover the Discord behaviour without a network: 60+ integration tests and the page's unit tests. The real gateway is checked by hand (exit check).
- Discord.Net is a dependency of `TroubleCouple.Integrations.Discord` only.
- Recent messages are empty after an API restart until new messages arrive.
- In-app notifications for failed announcements arrive with the notifications phase; until then failures show in "View logs".
