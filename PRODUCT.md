# Product

<!-- impeccable:product-schema 1 -->

## Platform

web

## Users

The two owners of the `troublecouple` Twitch channel, signed in with one shared account (D2c). They use the hub in three situations:

- **Before a stream:** plan the schedule, announce it, set up gaming sessions.
- **During a stream:** follow viewers and chat, handle held AutoMod messages, make clips.
- **After a stream:** review clips, read the numbers, update the community.

Checking the hub on a phone while away was not chosen as a main situation. Phone layouts exist and must keep working. Moderators may get access later. Community members never use the hub; they join sessions from Discord.

## Product Purpose

A private control room for the `troublecouple` Twitch channel and the TroubleCouple Clubhouse Discord server: stream schedule, clips, community, moderation, Discord bot, gaming sessions, analytics, notifications and search. Success: the owners prepare, run and wrap up a stream without switching between separate tools.

## Positioning

Everything in one place: Twitch, Discord and the community together, instead of the Twitch dashboard next to separate Discord bots.

## Operating Context

- Twitch (Affiliate channel) and Discord are the sources; their limits decide what a screen can honestly show.
- The channel goes live in scheduled evenings; workspace time is Europe/Amsterdam.
- Runs in Docker Compose on localhost today. A small VPS is the decided production host (D1); domain undecided.

## Capabilities and Constraints

- Feature scope and status: `docs/development-roadmap.md`. Decisions: `docs/open-decisions.md`. Anything missing goes there before it is built.
- No email in v1 (D18b). YouTube is "Coming later". StreamElements connects in Phase 10b; where tips and loyalty points appear is undecided.
- Chat text is not stored; held AutoMod texts are erased 30 days after they are resolved (D17).
- Interface in English now, prepared for translation; Dutch later (D19).
- The repository is public: no secrets and no personal account names in it.

## Brand Commitments

- Names: TroubleCouple Hub, TroubleCouple Clubhouse (Discord server), TC Bot.
- `troublecouple-hub-design/` is the visual source of truth. No features outside the design and the plan.

## Evidence on Hand

- Real data from the owners' own channel and server, in the running hub.
- The prototype contains sample data only. It must never be presented as real.
- There are no testimonials, customers or public usage figures.

## Product Principles

1. **One place, not one more place.** A task that spans Twitch and Discord is finished in the hub.
2. **Honest numbers.** Never invent data; say so when Twitch does not provide something.
3. **Fit the moment.** Before, during and after a stream ask for different things; live work must stay quick.
4. **Private by default.** Built for the two owners, without public pages.
5. **The design and the plan decide.** New ideas are recorded as decisions first.

## Accessibility & Inclusion

The roadmap requires keyboard and screen-reader labels as in the prototype, no serious axe violations on any page, and no motion under `prefers-reduced-motion`.
