# ADR-015: Gaming sessions (Phase 9)

Status: accepted, 1 Dec 2026

## Context

Phase 9 lets the team plan gaming sessions with the community (development-roadmap.md Phase 9, api.md §10, database.md §3.6, integrations.md §2). A community member joins from a Discord post, a team member joins in the hub, and a full session keeps a waitlist that promotes itself. Two people can take the last slot at the same moment, one from Discord and one from the hub. Discord requires an answer to a button click within 3 seconds.

## Decision

- **Capacity under a row lock.** The Domain decides joined or waitlisted (`GamingSession.Join` / `Leave`) and promotes the first waitlisted player. The service runs these inside a transaction that locks the session row (`SELECT … FOR UPDATE`), so two simultaneous joins can never fill a session past its maximum; the second one is waitlisted as number 1. Editing max players below the joined count is refused; raising it promotes from the waitlist.
- **Hub users are participants by `user_id`.** A participant is either a community member (`member_id`, joined from Discord) or a hub user (`user_id`, a team member joining in the hub). The channel's own account is never a community member (Phase 8 ruling), so it cannot be stored by `member_id`. A check makes exactly one of the two set; each participant has its own id, so the MVP (`mvp_participant_id`) can be either kind.
- **Button answers over REST; everything else through the outbox.** A Join or Leave click arrives on the gateway and is answered directly over REST with an ephemeral sentence, because the outbox would be too slow for Discord's 3-second limit. Clicks have their own queue and reader in the gateway, apart from chat and voice events, so a chat burst or raid never delays an answer; any failure while handling a click still answers "Something went wrong. Try again in a moment." Creating, editing and cancelling the post, the waitlist promotion DM and the 30-minute reminder go through the outbox (`discord.session.post`, `discord.session.dm`, `discord.session.reminder`) like every other Discord write (ADR-003, ADR-011). A DM refused because the member closed their DMs is logged once and not retried.
- **The ETag is a revision counter**, bumped by edit, cancel and result, as streams do. `xmin` would also move when the outbox stores the Discord message id and would refuse honest edits.
- **Sessions are community events.** Creating a session adds a `community_events` row of type `gaming_session`; editing keeps it in step and cancelling removes it, so the Overview and Community pages show sessions without code of their own.
- **Roles from the hub call Discord directly** (owner request 30 Nov 2026), like member actions in ADR-014, so the team sees Discord's answer. New roles never get permissions; managed roles, @everyone and roles at or above TC Bot's highest role are refused before Discord is called.

## Consequences

- A Join click in Discord needs the hub to be running to get an answer; while it is down, Discord shows "This interaction failed" and the member tries again later.
- A session's post can lag behind the hub by one outbox run (seconds). The ephemeral answer is always current, because it comes from the same transaction.
- The team can change Discord roles without opening Discord, but only cosmetic ones: permissions stay a Discord decision.
