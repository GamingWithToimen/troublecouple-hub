# TroubleCouple Hub

A private control room for the `troublecouple` Twitch channel and the TroubleCouple Clubhouse Discord server: stream schedule, clips, community, Discord bot, gaming sessions and analytics.

Status: version 1.0 (Phases 1–11 built). See [`docs/development-roadmap.md`](docs/development-roadmap.md).

- Design: [`troublecouple-hub-design/`](troublecouple-hub-design/) is the visual source of truth (open `index.html`).
- Docs: [`docs/`](docs/) (architecture, database, API, integrations, decisions, ADRs).

## Run it locally

Requirements: Docker Desktop, .NET 10 SDK, Node.js 22+.

```bash
cp .env.example .env        # then fill in POSTGRES_PASSWORD (and the same password in ConnectionStrings__Default)
make up                     # Windows: ./dev.ps1 up
```

| URL | What |
|---|---|
| http://localhost:5173 | The hub (Vite dev server, proxies `/api`, `/hubs` and `/health` to the API) |
| http://localhost:5080/health/live | API liveness (process up) |
| http://localhost:5080/health/ready | API readiness: database reachable and migrations applied |
| http://localhost:5173/api/workspace | First API endpoint, read from PostgreSQL (also shown on the Overview) |

The first start takes a few minutes: the containers restore NuGet and npm packages. `docker compose logs -f api` shows
when the API is listening.

Other commands (`make <name>` or `./dev.ps1 <name>`): `down`, `logs`, `migrate`, `test`, `test-server`, `test-web`, `lint`, `e2e`.

## Sign-in with Twitch

Only the troublecouple channel account can sign in (decision D2c, ADR-010). Until the steps below are done, the hub runs but the sign-in button answers "Twitch sign-in is not configured".

1. Create an application at <https://dev.twitch.tv/console/apps>. Use the OAuth redirect URL `http://localhost:5173/api/auth/callback/twitch` and category "Website Integration".
2. Put its client id and a new client secret in `.env` as `Twitch__ClientId` and `Twitch__ClientSecret`. Never commit them; `.env` is git-ignored.
3. Set `Bootstrap__OwnerTwitchUserId` to the numeric Twitch user id of the troublecouple account (not the login name).
4. Restart the API: `docker compose restart api`.
5. Open <http://localhost:5173>, choose **Continue with Twitch** and approve the permissions. The first sign-in lands on the setup step.

`DataProtection__KeyEncryptionKey` (32 random bytes, base64) encrypts the key ring that protects the stored Twitch tokens. Keep it with your other secrets. Changing it means signing in again.

## Twitch schedule sync (outbox)

Changes to streams reach Twitch through the outbox (ADR-003, ADR-011). The API delivers `outbox_messages` every few seconds:

- A stream shows **Synced to Twitch**, **Waiting to sync** or **Twitch sync failed** (with Retry) in its detail panel.
- While Twitch is unreachable, messages retry after 1, 5, 15 and 60 minutes before they fail.
- Look at the queue in the database: `docker compose exec db psql -U "$POSTGRES_USER" -d "$POSTGRES_DB" -c "select type, status, attempts, next_attempt_at, last_error from outbox_messages order by created_at desc limit 20"`.

## Live data and analytics

While the API runs, it keeps an EventSub WebSocket open with the broadcaster token (ADR-012). Going live on the troublecouple channel turns the Overview console live within a minute. The sidebar shows LIVE, and viewers, chat/min and new follows update every minute without a reload. When the stream ends, its stats show up in Stream Management, on the Overview and in Analytics.

- **See it locally:** sign in, connect Twitch, then go live on the channel (a short test stream is enough). `GET /api/live` shows what the hub sees.
- **Twitch CLI (optional):** `Twitch__EventSubUrl` points the socket at another server, such as `twitch event websocket start-server`, to try reconnects and keepalives. The hub still creates its subscriptions on the real Twitch API.
- **Older streams:** Stream Management → List → **Import from Twitch** (the last 7 days) and **Import CSV**. For the CSV, use Creator Dashboard → Analytics → Export data, which exports by day (D28).
- **Background jobs** (EventSub, minute samples, the 00:05 daily snapshot) are off with `Jobs__Enabled=false`.

## Clips

Clips and highlights come from Twitch on their own (integrations.md §1):

- **New clips:** every 5 minutes, from the last 48 hours.
- **Highlights:** every 30 minutes.
- **View counts:** every hour for clips under 30 days old, and once a day (03:00) for all clips.
- **Sync from Twitch** on Content & Clips does the first two at once.

New items arrive as **Processing**, raise the "clips to review" badge, and show a toast when Settings → Notifications → New clip → In-app is on. The team sets Published, Draft or Archived (D6):

- Statuses are hub-only for clips.
- Archiving a **highlight** deletes it on Twitch after a confirmation and a 7-second Undo window.
- "New highlight" opens Twitch's video producer, because Twitch has no API for it (D4).
- **Import all from Twitch** brings in the clips made before the hub. Older clips come in as Published.
- **Upload mp4** (D31) adds your own clip files, at most 500 MB each. They stay in the hub (Twitch has no upload API). Files live in the `media` Docker volume (`Media__Root`, default `/data/media`). Back it up with the database.

## Discord

TC Bot is the hub's own Discord bot (Phase 7, ADR-013). Set it up once in the [Discord Developer Portal](https://discord.com/developers/applications):

1. **New Application** "TC Bot". Under **Bot**, turn on **Server Members Intent** and **Message Content Intent** (Presence stays off).
2. Under **Installation**, set the install link to **None**; then under **Bot**, turn **Public Bot** off so only you can add it.
3. Under **OAuth2 → Redirects**, add `http://localhost:5173/api/integrations/discord/callback` (and the production URL later).
4. Put the keys in `.env`: `Discord__ClientId`, `Discord__ClientSecret`, `Discord__BotToken`, `Discord__RedirectUri`, then `docker compose up -d api`.
5. In the hub: **Settings → Integrations → Connect Discord**, choose the server, add TC Bot.

Without the keys the hub runs normally and TC Bot stays offline. What TC Bot does:

- **Go-live alert** in the go-live channel (default #live-now) with the chosen mention; once per stream.
- **Schedule post** in #stream-schedule: one message with the next 7 days, edited when the schedule changes. Turn it off under Stream notifications if you keep your own schedule message there.
- **Discord roles from the hub**: on the Discord page, **New role**, or click a role to change its name, color, "show separately" and "@mention" settings, or delete it. Roles are created without permissions; managed roles and roles above TC Bot's own are left alone.
- **Clip feed** in #stream-clips when a clip is set to Published (D32), the 1,000-view alert, and **Share to Discord** from the clip preview.
- **Raid alert** when you raid another channel (off by default), **welcome messages** in #new-peeps.
- **Announcements** from the Create menu or the Overview (10 a minute at most).
- **Moderation tools** you turn on: AutoMod rules, link blocking, a caps filter, raid protection, slow mode, verification level (D11).
- Counts messages per channel and day. Message text is never stored; "Recent messages" holds the last 5 in memory (D17).

## Community and moderation

The Community page (Phase 8, ADR-014) puts everyone who follows, subscribes, chats or joins the Discord in one list.

- **Members** come from Twitch (followers, subscribers, VIPs, moderators, bans) and the Discord server, synced every 15 minutes and kept current by EventSub in between. Watch hours are estimated from the chatter list while live (D7b); chat text is never stored (D17).
- **Member drawer** (click a row): stats, recent activity, private team notes, Give/Remove VIP, Timeout (10 minutes), Ban with a reason, Unban. When the member is linked to Discord, the same action is applied on Discord too.
- **Link Discord**: linking is manual (D7). Open a Twitch member, choose **Link Discord** and pick their Discord account.
- **AutoMod queue**: messages Twitch AutoMod holds show up within seconds. Allow releases them in chat; Deny keeps them hidden and times the author out for 10 minutes. Twitch drops a hold after about 5 minutes.
- **Recent activity**: follows, subs, gifts, raids and Discord joins, live.
- **Community events**: **Create event** (or Create → Create community event). A Discord event also becomes a scheduled event on the Discord server.
- **Export list** downloads the filtered member list as CSV.

## Notifications and search

The bell and the Discord DMs follow Settings → Notifications. Pick there which server members (at most two) get the DMs; quiet hours hold DMs back. The weekly report comes on Monday at 09:00. Press `/` to search, `S` to schedule a stream, `G` to plan a session.

## Gaming sessions

Plan sessions with the community on **Gaming Sessions** (Phase 9, ADR-015): **Schedule session** (or Create → Plan a gaming session) posts the session in #looking-for-group with **Join** and **Leave** buttons. A community member joins from Discord and shows up in the hub at once; team members join in the hub. A full session has a waitlist that promotes itself and DMs the promoted player, and everyone joined gets a reminder 30 minutes before start. Hosts edit or cancel a session from its detail, and add the result and MVP once it has been played. Sessions also show on the stream calendar.

## Database

PostgreSQL 17 runs in the `db` service; data lives in the `pgdata` volume.

- **Credentials** come from `.env` only: `POSTGRES_USER`, `POSTGRES_PASSWORD`, `POSTGRES_DB`, and the same values in
  `ConnectionStrings__Default`. Generate a password, for example `openssl rand -base64 18`.
- **Migrations** are applied automatically when the API starts in Development (and in tests). To apply them by hand:
  `make migrate` / `./dev.ps1 migrate`.
- **New migration** (from `server/`): `dotnet tool restore` then
  `dotnet ef migrations add <Name> --project src/TroubleCouple.Infrastructure --startup-project src/TroubleCouple.Api --output-dir Persistence/Migrations`.
  Never edit a migration that has been applied anywhere (docs/database.md §1).
- **psql**: `docker compose exec db psql -U troublecouple -d troublecouple`.
- **Start over** (deletes all local data): `docker compose down -v` then `make up`.
- **Integration tests** do not use this database: they start their own PostgreSQL with Testcontainers, so Docker must
  be running.

## Logging and errors

- The API logs one JSON object per line outside Development (built-in JSON console formatter); Development keeps the
  readable console. Every response carries `X-Correlation-Id`, and every log entry of that request contains it.
- Errors are RFC 7807 problems (`application/problem+json`) with a `traceId`; exception details never reach the client.

## Production

One Docker image serves the API and the site; Caddy adds HTTPS; backups run every night. The full guide, from an empty
server to a tested restore, is [`docs/deploy.md`](docs/deploy.md). Short version:

```bash
cp .env.production.example .env.production   # fill in; never commit
make prod-up                                 # ./dev.ps1 prod-up on Windows
make backup && make restore-test             # PASS means the backup restores
```

## Troubleshooting

| Symptom | Fix |
|---|---|
| `/api/...` on port 5173 returns the HTML page instead of JSON (the Overview says "The hub API is not reachable") | The API is still starting, or Vite restarted itself after a config change (for example after switching branches) and lost its proxy. Check `docker compose logs api`, then `docker compose restart web`. |
| `POSTGRES_PASSWORD` error on `make up` | Copy `.env.example` to `.env` and fill in the password. |
| Integration tests fail to start | Start Docker Desktop; Testcontainers needs it. |

## Repository layout

| Path | What |
|---|---|
| `server/` | ASP.NET Core solution: `src/` (Domain, Application, Infrastructure, Integrations.Twitch, Integrations.Discord, Api) and `tests/` |
| `web/` | React + TypeScript + Vite + Tailwind v4 SPA |
| `docs/` | Architecture, database, API, integrations, roadmap, decisions, ADRs, plans |
| `troublecouple-hub-design/` | The clickable prototype (visual source of truth) |

Secrets never go in the repository: only `.env.example` with names. See `docs/architecture.md` §8.

## Checks

CI (GitHub Actions, `.github/workflows/ci.yml`) runs on every pull request: server format check, build with warnings as errors, unit and integration tests (Testcontainers), web lint, tests and build, a gitleaks secret scan and dependency audits.

Run the same secret scan locally before every commit:

```bash
git config core.hooksPath .githooks   # once; needs gitleaks installed (winget install gitleaks)
```
