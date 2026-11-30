# ADR-014: Community and moderation (Phase 8)

Status: accepted, 30 Nov 2026

## Context

Phase 8 adds one member list across Twitch and Discord, a review queue for messages Twitch AutoMod holds, member actions (VIP, timeout, ban, unban), an activity feed and community events (development-roadmap.md Phase 8, api.md §8, database.md §3.5–3.6). Until now every write to Twitch and Discord went through the transactional outbox (ADR-003, ADR-011): durable, retried, and never blocking the request.

## Decision

- **AutoMod allow/deny and member actions call Twitch directly**, in the request. A held message expires on Twitch after about 5 minutes, and a moderator clicking Timeout expects the person to be timed out now, with an error they can see if Twitch refuses. A retry minutes later through the outbox would be wrong (the hold is gone) or surprising (a timeout arriving late). A Twitch refusal is a 409 "Twitch refused: {message}"; nothing is stored as done. Every action is logged in `moderation_actions`.
- **The Discord half goes through the outbox** (`discord.member.action`, `discord.event.create`), best effort. Discord is a second place for the same decision; a Discord failure never undoes or blocks the Twitch action. The response says whether a Discord half was queued, so the toast can say "Applied on Twitch and Discord." or "Applied on Twitch.".
- **Members are keyed per platform.** `community_members` has a unique `twitch_user_id` and a unique `discord_user_id`. A Discord member is its own row until a moderator links it to a Twitch row (D7, manual only); linking merges the rows and unlinking splits them again. There is no automatic matching on names: a wrong link would put a ban on the wrong person.
- **The display role is derived**, never stored: Banned > Moderator > VIP > Subscriber > Follower, and "Discord" for a Discord-only member.
- **No chat text** (D17). Chat messages only bump counters and timestamps. The AutoMod queue keeps the held text so it can be reviewed, and a daily job blanks it 30 days after the item was resolved.
- **Ban and unban outside the hub are reconciled by the 15-minute sync** rather than `channel.ban` / `channel.unban` EventSub, which keeps the subscription count down; bans made in the hub update the row at once.

## Consequences

- Allow, deny and member actions need Twitch to be reachable at that moment; when it is not, the moderator sees the error and tries again. That is the honest answer for actions that only make sense now.
- Discord can lag behind Twitch by one outbox cycle, or miss an action when the bot lacks a permission; the outbox log shows it.
- A person active on both platforms appears twice until someone links them.
