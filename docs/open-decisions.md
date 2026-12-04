# TroubleCouple Hub: open decisions and missing information

Status: all decisions answered on 28 Nov 2026 (see section 0). StreamElements was dropped on 4 Dec 2026 (D4b, changed)

Each decision has a recommendation. "Approve all recommendations" is a valid answer; then only the missing information in section B is needed before Phase 1 starts.

## 0. Answers recorded (28 Nov 2026)

| # | Decision | Answer | Consequence for the build |
|---|---|---|---|
| D1 | Hosting | **Small VPS** with Docker Compose + Caddy | Domain/subdomain chosen later (B9 "later") |
| D2 | Sign-in | **c) Shared `troublecouple` Twitch login** | One hub account. Signing in with the channel account also connects the broadcaster token in the same step. "Switch account" and the setup step "Invite your co-host" are removed. The audit log cannot tell the two of you apart. **2FA on the troublecouple Twitch account is essential**, because that login now opens the hub |
| D3 | Permissions | Yes | With one shared account and no moderators (B7), v1 has a single Owner role. The permission model stays in code so moderators can be added later |
| D14 | Tailwind | v4 | |
| D4 | New highlight | a) open Twitch's highlighter | |
| D4b | YouTube / StreamElements | ~~c) build StreamElements now~~ **Changed 4 Dec 2026: StreamElements is dropped.** The owner has no use for it. YouTube stays "Coming later" | No StreamElements card, provider or endpoints; Phase 10b is cancelled. Migration `DropStreamElements` removes it from the `ck_integrations_provider` check |
| D5 | Clip likes | **b) replace with "views in first 24 h"** | Clip sync stores a 24 h view snapshot; "Best engagement" sort becomes "Fastest start" (views in first 24 h) |
| D6 | Clip statuses | "no" (needs clarification) | See open question below |
| D7 | Twitch ↔ Discord linking | **b) manual only** | Link/unlink in the member drawer; no `/link` command |
| D7b | Watch hours | a) estimate from chatter list | |
| D7c | Sub role | a) Discord's built-in Twitch integration | Not known yet if it is enabled (B5); the connect flow will check for a managed Twitch role |
| D8 | Description/tags | a) hub + Discord only | |
| D9 | Unavailable analytics | a) replace with own measurements | Plus B11: CSV import of past stream stats later |
| D11 | Discord moderation | Twitch-only queue, **bot-side caps filter** | Needs Message Content intent + Manage Messages |
| D10, D12, D13, D15, D16, D17 | | OK / yes as recommended | |
| D18 | Email | **b) no email in v1** | Notification matrix shows the Email column disabled ("coming later"); weekly report goes to in-app / Discord DM; no SMTP service, no Mailpit needed |
| D19 | Language | a) English now, i18n-ready | |
| D20 | Bio hint | a) "Shown to your team" | |

Information received:

- B1 Channel is **Affiliate**, so the Twitch schedule API is available.
- B2/B3 Both owners can sign in to the channel account; their personal Twitch accounts are not used for hub sign-in (D2c).
- B4 **TC Bot is new**; we build it.
- B5 You own the Discord server; Twitch integration status unknown.
- B6 Real channel list received (screenshot). Proposed defaults, all changeable in Settings:

| Hub feature | Default channel |
|---|---|
| Go-live alert | #live-now |
| Stream schedule post | #stream-schedule |
| Announcements | #announcements |
| Clip feed | #stream-clips |
| Highlights | #stream-highlights |
| Welcome messages | #new-peeps |
| Gaming session posts | #looking-for-group |
| Session voice channels | Gaming Room, stream gaming, General Voice |
| Bot test messages, bot log, AutoMod alerts | #mod-log |

  Role names (Stream Pings, Moderators, VIP, Twitch Subscriber) are read from the server at connect time, not hard-coded.
- B7 Users: only the two of you.
- B8 Game lists from Twitch search with favourites pinned.
- B9 Domain: later.
- B10 GitHub repository: still to be created (this session cannot create repositories).
- B11 Import past stream stats: yes, later phase.

### Answered in the second round (28 Nov 2026)

| # | Question | Answer | Consequence for the build |
|---|---|---|---|
| D6 | Clip statuses | **Statuses reach Twitch where the API allows it.** Twitch has no API to delete or change clips, so for clips the status stays hub-only. For **highlights**, setting **Archived** deletes the highlight on Twitch (`DELETE /helix/videos`, scope `channel:manage:videos`), after a confirmation and the 7-second Undo window (same pattern as D16). "Processing" keeps its name | Highlight archive is an outbox write; `channel:manage:videos` is added to the broadcaster scopes in Phase 4; clip rows never call Twitch |
| D4b follow-up | Where StreamElements tips and loyalty points appear | **No longer applies:** StreamElements was dropped on 4 Dec 2026 (D4b) | None |
| D21 | Repository and CI | **Public GitHub repository** `troublecouple-hub` with **GitHub Actions** | Nothing secret may ever be committed: `.env.example` only, gitleaks in pre-commit and CI. Personal account names are kept out of the docs |
| D22 | Background work and desktop app | **As in the architecture:** background services run in-process in the API host (ADR-001). No separate Worker Service and no MAUI/WPF desktop app in v1 | Module boundaries stay in code so a Worker host can be split off later |
| D23 | Local tooling on Windows | Makefile for Linux/VPS plus `dev.ps1` with the same commands for Windows | README documents both |
| D24 | Broadcaster token in Phase 3 | **Store it now.** Signing in with the troublecouple account requests the broadcaster scopes and stores the tokens encrypted (Data Protection, key ring encrypted with `DataProtection__KeyEncryptionKey`) in `integrations` | Part of Phase 4 item 1 (token storage) moves to Phase 3; no second sign-in later |
| D25 | Team in Phase 3 | **Roles and permission policies in code (D3), no invitations yet.** The Team list shows the shared account | Invitations come when moderators are needed |
| D26 | Avatar upload | **No upload in v1.** The Twitch profile picture is always used | No `avatar_path`, no upload endpoint; the Profile tab shows the Twitch picture only |
| D27 | Past streams in Stream Management (28 Nov 2026) | **Both:** (1) "Import from Twitch" now (Phase 4): past broadcasts Twitch still keeps (7 days on Affiliate) become ended streams; a broadcast within −60/+120 min of a scheduled stream completes that stream (D10). Twitch VODs carry no game, so imported streams have no category ("Twitch broadcast"). (2) CSV import of the Creator Dashboard export (B11) in Phase 5, with avg/peak viewers and followers | `POST /api/streams/import`; `streams.category_id` nullable; duration check widened to 1–2880 min for real broadcasts; CSV import task added to Phase 5 |
| D28 | CSV import format (28 Nov 2026, decided during Phase 5 because the planned format does not exist) | **The Creator Dashboard export by day.** Twitch has no per-stream "Stream Summary" CSV; Analytics → Export data gives "Analytics and Revenue by day" (Date, Average Viewers, Max Viewers, Follows, Minutes Streamed, Chat Messages, …). Days with streamed minutes before today are imported: the one stream of that day (Amsterdam time, ended or a planned stream never seen live) gets the numbers; a day without a stream becomes an ended "Twitch stream" at 12:00 with a note that the start time is unknown; a day with two or more streams that all ended under the same title is one stream restarted on Twitch: the parts are joined into the first (start of the first to end of the last; the other parts are deleted but keep their Twitch id) and it gets the numbers (owner's choice, 28 Nov 2026); a day with different streams is skipped and reported; streams the hub measured keep their own numbers. Re-importing is idempotent | `POST /api/streams/import-csv`; CSV-created streams carry `twitch_stream_id = csv:<day>` and no `actual_started_at`, and the start-time heatmap leaves them out. Days with different streams on one day stay skipped |
| D29 | Making clips from the hub (28 Nov 2026, owner's request during Phase 6) | **"Clip it" while live.** The live console on the Overview gets a "Clip it" button: Twitch's Create Clip (`POST /helix/clips`) captures the last 30 seconds of the stream. The hub shows the edit link Twitch returns, and the clip arrives in Content & Clips as Processing with the next sync. Needs scope `clips:edit`; the owner signs in again once to grant it, and until then the button explains that. Clipping past broadcasts (Twitch's "Create Clip From VOD", open beta since Dec 2025) is **not** part of D29 | `clips:edit` added to the broadcaster scopes; `POST /api/live/clip` (`clips.write`); integrations.md §1 no longer says the hub never creates clips |
| D30 | Clips from past streams (29 Nov 2026, owner's request during Phase 6) | **"Clip from VOD" on an ended stream**, with Twitch's Create Clip From VOD (`POST /helix/videos/clips`, open beta since Dec 2025). In the stream detail the owner gives the moment the clip **ends, counted from the start of the stream** (h:mm:ss), a length of 5–60 s (default 30) and a title (≤ 140). The hub finds the Twitch recording that covers that moment (so a restarted stream joined under D28 still works) and sends the offset in that recording. Only while Twitch keeps the recording (14 days for Affiliates). Beta caveat from Twitch: the clip can start slightly off the requested time | Scope `channel:manage:clips` (same re-sign-in as D29); `POST /api/streams/{id}/clip` (`clips.write`) |
| D32 | Discord clip feed and sharing uploads (29 Nov 2026, Phase 7) | **The #stream-clips feed posts a clip when the team sets it to Published**, not when Twitch makes it, so the feed only shows clips the team wanted (Twitch's API cannot say whether a clip is published). Each clip is posted once automatically; "Share to Discord" posts any clip on demand. Uploaded mp4s are attached to the post when they fit the server's file limit (10 MB, 50 MB at boost level 2, 100 MB at level 3); larger files get a clear message | `clips.discord_posted_at`; `POST /api/clips/{id}/share` |
| D31 | Uploading mp4 clips (29 Nov 2026, owner's request during Phase 6) | **Short mp4 clips uploaded to the hub** sit in Content & Clips as a third kind, "Upload", next to Twitch clips and highlights: title (the file name by default), status (they start as Draft), search, filters and a video player in the preview. One file at a time from the browser with a progress bar; **mp4 only, at most 500 MB per file**. Files are stored by the API in a Docker volume (`Media:Root`), never sent to Twitch (Twitch has no upload API). Archiving is hub-only; files are kept. Sharing to Discord follows with the Discord phase | `clips.kind` adds `upload`; `POST /api/clips/upload` (multipart), `GET /api/clips/{id}/media` (range requests); volume `media` |
| D33 | Who gets the Discord DMs (2 Dec 2026, Phase 10) | **At most two server members, picked in Settings → Notifications.** Nobody picked = no DMs | `user_preferences.dm_recipient_ids` |
| D34 | Weekly report (2 Dec 2026, Phase 10) | **Monday 09:00 workspace time**, over the previous Monday–Sunday, compared with the week before. A week without streams sends nothing | Minute job; dedupe per week |
| D35 | Live work first on the Overview (2 Dec 2026, after the design critique) | **"Review held (n)" in the live console**, shown when messages are held or the count is unknown; "Schedule stream" is a secondary button while live | Deviates from the prototype; the greeting again says what is waiting, as the prototype does |
| D36 | Button contrast (2 Dec 2026, after the design critique) | **White text on primary buttons has at least 4.5:1 in every accent**, and on the account avatar | New token `--accb`; `--acc` itself does not change |
| D37 | Signing out everywhere (4 Dec 2026, Phase 11 security review, **open**) | **Recommendation: store sessions in the database** so Logout ends that session on the server and Settings can offer "Sign out everywhere". Until then a copied session cookie stays valid until it expires (14 days, sliding). The cookie is HttpOnly and Secure, so copying it needs access to the device | Not built in Phase 11; ASVS 3.3.1 is "partly" in `docs/security/asvs-l2.md` |

Also settled: no `mailpit` service in Docker Compose (D18b, no email in v1).

Note for D4b (YouTube): Twitch has since released a Get Clips Download endpoint, so uploading clips to YouTube may become possible later. YouTube stays "Coming later" in v1.

## A. Decisions (original questions)

### Must decide before Phase 1

| # | Question | Options | Recommendation |
|---|---|---|---|
| D1 | **Where will the hub run?** | (a) Home server / NAS with Docker; (b) a small VPS (e.g. Hetzner, DigitalOcean); (c) Azure App Service + Azure PostgreSQL | (b) A small VPS with Docker Compose and Caddy for TLS. Cheap, always on, simple. Needs a domain or subdomain (e.g. `hub.troublecouple.tv`). No separate staging |
| D2 | **How do people sign in, and what happens to "Switch account", "Change password" and "Two-factor authentication"?** | (a) Everyone signs in with their own Twitch (or Discord) account; no hub passwords; the channel connection is stored separately; "Switch account" signs out and back in; Account tab shows the linked login instead of password/2FA. (b) Same, plus a local password and authenticator 2FA. (c) Both of you share the `troublecouple` login | (a). It removes password storage and makes "who did what" visible in the audit log. It changes three small UI elements (switch account behaviour, two Account rows) |
| D3 | **What can the co-owner and moderators do?** | See the permission table in `architecture.md` §6 | Co-owner: everything except Delete workspace. Moderators: only the areas granted per person (Community, Discord, Clips, Sessions), may timeout and ban with a reason, may not give VIP, cannot see Analytics or Settings → Integrations/Team. Pages they cannot use are hidden from their sidebar |
| D14 | Tailwind version | v4 (CSS-first, container queries built in) or v3 (matches the handoff's config excerpt) | v4 |

### Platform limits that change what a screen shows

| # | Question | Options | Recommendation |
|---|---|---|---|
| D4 | **"New highlight" button** (export a highlight from a VOD). Twitch has no API for this | (a) Button opens the Twitch highlighter for the VOD in a new tab; (b) remove the button | (a). Same button, honest behaviour; the new highlight appears in the hub on the next sync |
| D4b | **YouTube and StreamElements in v1?** Automatic YouTube upload is not possible with official APIs (Twitch highlight files cannot be downloaded via API). No screen shows StreamElements data | (a) Show both cards as "Coming later" (like Kick); (b) remove them; (c) build StreamElements connect only | (a) |
| D5 | **Clip likes and engagement %.** Twitch clips have no likes | (a) Remove likes, the engagement % and the "Best engagement" sort; (b) show views only and replace engagement with "views in first 24 h" | (a) |
| D6 | **What do clip statuses mean?** Twitch has no publish/draft/archive for clips | Hub-only review workflow: new synced clips start as "Processing" ("to review"), the team sets Published, Draft or Archived. Archived clips are hidden from lists by default. Nothing changes on Twitch | As described. Please confirm that is the intent. Rename "Processing" to "To review"? (Small text change; recommend keeping "Processing" for parity unless you prefer clearer wording) |
| D7 | **Linking a person's Twitch and Discord accounts** (one member list, actions on both platforms) | (a) Members run `/link` in Discord, which reads their verified Twitch connection; team can also link manually; (b) manual only; (c) name matching | (a) with manual fallback; name matches only as suggestions |
| D7b | **"Watch hours" per member.** Twitch does not provide it | (a) Estimate from chatter list samples every 5 min while live (only counts people in chat lists); (b) replace with "Streams attended" from the same data; (c) remove the column | (a), labelled "Watch hours (est.)" in the tooltip |
| D7c | **Twitch subscriber role on Discord** | (a) Use Discord's built-in Twitch integration and show its role as "Synced with Twitch"; (b) build our own sync (needs linking for everyone) | (a). The "Subscriber role sync" bot switch then only controls whether the hub shows/uses it |
| D8 | **Stream description and tags.** The Twitch schedule has no description or tags; Twitch tags cannot contain spaces | (a) Keep both hub-only (shown in the hub and in the Discord post); (b) also set channel title, category and tags on Twitch when the stream goes live (tags lose their spaces, e.g. "ViewerGames") | (a) for v1 |
| D9 | **Analytics that Twitch cannot provide: retention, average watch time, audience heatmap.** Also: all charts start empty, Twitch has no viewer history before the hub runs | (a) Retention becomes "Audience over the stream" (concurrent viewers as % of the peak, last stream vs 30-day average); avg watch time tile removed; heatmap becomes "Average viewers by start time" from your own streams. (b) Hide all three. (c) Allow manual CSV import from the Twitch Creator Dashboard to fill history and watch time | (a), plus a one-off import of past stream summaries if you can export them from the Twitch dashboard (optional, later) |
| D11 | **Discord moderation.** Discord cannot hold a message and release it later; the caps rule cannot be a native AutoMod rule | Review queue is Twitch-only; Discord AutoMod blocks show as counts. Caps filter: (a) bot deletes messages over 70 % capitals (needs Message Content intent + Manage Messages); (b) drop the caps switch | Twitch-only queue; (a) for caps |

### Missing UI or behaviour in the design

| # | Question | Recommendation |
|---|---|---|
| D10 | Matching a live broadcast to a planned stream | Match the scheduled stream that starts between 60 min before and 120 min after go-live; otherwise record it as an unplanned stream in the calendar and analytics |
| D12 | Gaming sessions: no edit or cancel form, and no way to enter a past session's Result and MVP | Reuse the session form for Edit and add Cancel (same modal pattern as streams). Add a small "Add result" form on past sessions (result text + MVP picker). Both use existing components only |
| D13 | TC Bot items without a spec: welcome message text, birthday shout-outs (no birthday data), "View logs" (the design mentions commands), "New role" (role editor) | Welcome text: editable template like the go-live one. Birthday: switch stays disabled ("coming later"). Logs: list of the bot's recent actions. New role: opens Discord's role settings in a new tab. No slash commands in v1 |
| D15 | Who joins gaming sessions, and how is "Who can join" enforced? | Community members join with the Join/Leave buttons on the Discord post; team members can also join in the hub. "Subscribers" and "VIPs and mods" are enforced from Discord roles (Twitch Subscriber role, VIP, Moderators), "Discord members" = anyone in the server |
| D16 | Undo for Disconnect and Delete stream (tokens and Twitch segments cannot come back once removed) | Delay the external part until the 7-second Undo window has passed; then revoke/delete. The hub change is immediate |
| D17 | Privacy and retention: store chat text? | Do not store Twitch or Discord chat text, only counts. Keep the last 5 Discord messages in memory for "Recent messages" (needs Message Content intent). Held AutoMod messages kept 30 days after resolution. Viewer samples 13 months. Full table in `database.md` §6 |
| D18 | Email provider for notification emails and the weekly report | A transactional provider with an EU region (e.g. Postmark, Mailgun EU, Brevo) from a `hub@` address on your domain. Or skip email in v1 and keep In-app + Discord DM |
| D19 | Language setting offers Nederlands, but the UI is English | Build with an i18n layer from day one but ship English only; Dutch translation as a later phase. Or remove the Language field for now |
| D20 | Profile bio says "Shown on your public community page", which does not exist | Change the hint to "Shown to your team", or remove the bio field |

## B. Missing information (needed from you)

1. **Twitch channel status:** is `troublecouple` Affiliate or Partner? The schedule API requires it.
2. **Who connects the channel:** which person signs in to the `troublecouple` Twitch account once to connect it? Do you and your co-host each have a personal Twitch account for signing in (D2a)?
3. **Twitch user ids or usernames** for the owner bootstrap and the co-host invite.
4. **Existing TC Bot:** the prototype shows "TC Bot v2.3.1, up 18 days". Is there an existing bot with code we should reuse or replace, or is TC Bot new?
5. **Discord server:** do you own TroubleCouple Clubhouse (Manage Server permission), and is Discord's built-in Twitch integration already enabled?
6. **Channel and role names:** confirm `#announcements`, `#stream-schedule`, `#game-night`, `#clips`, `#welcome`, `#bot-test`, roles `@Stream Pings`, `Moderators`, `VIP`, `Twitch Subscriber`. These become settings, not hard-coded, but defaults help.
7. **Moderators:** who gets access at launch and which areas (prototype: NachtUil with Community, Discord, clips; pixelpanda_ with Community, clips).
8. **Game list:** should the session game picker and stream category list come from Twitch category search (any game), with your favourites pinned at the top? (Recommended.)
9. **Domain and email:** which domain or subdomain can we use, and which sender address.
10. **GitHub repository:** please create an empty repository (for example `troublecouple-hub`) and attach it to this project so the code and these docs can live there.
11. **Past analytics:** do you want to import past stream summaries from the Twitch Creator Dashboard export (D9c)?

## C. What happens after approval

1. Copy these docs into the repository under `docs/`, plus `docs/adr/001…008`.
2. Start Phase 1 (foundations) as the first small pull requests, as described in `development-roadmap.md`.
