# Phase 11: Hardening and release (design)

Status: draft for the owner's approval · 4 Dec 2026

## Intent

Make the hub ready to run for real: safe on the open internet, usable by keyboard and screen reader, quick to load, and
packaged so that putting it on a server is a short, boring step. The owner has **no VPS or domain yet** (B9 "later"),
so this phase prepares everything and proves it locally; going live is a later, small step.

## Goals

1. **Security** (roadmap 11.1): an OWASP ASVS level 2 checklist walked and recorded, CSP and security headers, rate
   limits on sign-in, dependency audit and secret scan (both already in CI; keep them green).
2. **Accessibility** (11.2): axe in Playwright on every page with no serious or critical violations, and a recorded
   keyboard walkthrough.
3. **Performance** (11.3): query plans checked for the analytics queries (indexes added where a plan shows a sequential
   scan on a growing table), lazy-loaded routes, and a bundle size budget enforced in CI.
4. **Production package** (11.4): a production image, `docker-compose.prod.yml` with Caddy for TLS, nightly backups
   with a restore that is actually tested, and health monitoring.
5. **Data retention and Delete workspace** (11.5): the retention table in `database.md` §6 enforced by a daily job,
   and Delete workspace working end to end.
6. **Release v1.0** (11.6): version, changelog, tag and GitHub release.

## Non-goals

- Deploying to a server, buying a domain, DNS, or choosing an uptime service. The deploy guide covers those steps.
- New features or screens beyond the Danger zone that the prototype already designs.
- A staging environment (D1: none).
- Email (D18b).

## Anti-goals

- Anything that breaks local development: `./dev.ps1 up` and the dev compose stay as they are.
- A CSP or header so strict that Twitch/Discord images, clip previews or the realtime connection stop working.
- Backups that exist but were never restored.
- Secrets or personal account names in the repository (it is public).

## Constraints

- Everything lands on **one branch, `phase-11/hardening-release`, as one PR** (owner's choice, 4 Dec 2026).
- CI must stay green; the visual comparison with the prototype must still pass.
- Architecture already decides: same-origin API + SPA, a single `api` image that also serves the built SPA, Caddy
  in front, nightly `pg_dump` (architecture.md §8, database.md §6, D1).
- Uploaded clips live in the `media` volume (D31); a backup without it is incomplete.

## Approaches

| | Approach | Trade-off |
|---|---|---|
| 1 | Five small PRs, one per roadmap item, then a tag | Easy to review, but more rounds |
| 2 | **One branch and one PR for the whole phase (chosen by the owner)** | One review of a large change; the PR description and the ASVS checklist carry the structure |

Technical calls inside the chosen approach (Claude's calls, open to correction):

- **Image:** multi-stage `Dockerfile` (Node builds the SPA, .NET SDK publishes the API, runtime image `aspnet:10.0`
  serves both; SPA from `wwwroot` with a fallback to `index.html`). Non-root user.
- **Proxy:** Caddy with the domain from `.env` (`HUB_DOMAIN`). Locally `HUB_DOMAIN=localhost` gives Caddy's own
  local certificate, so the production stack can be tried on a laptop.
- **Backups:** a small `backup` service (postgres:17 image with a cron loop) writes a compressed `pg_dump` and a tar
  of the `media` volume nightly, keeping 14 daily and 8 weekly copies (database.md §6). `scripts/restore.sh` restores
  both. A CI-free test script (`./dev.ps1 restore-test` / `make restore-test`) takes a backup, restores it into an
  empty database and compares row counts.
- **Monitoring:** container healthcheck on `/health/ready` with `restart: unless-stopped`; the deploy guide names
  the external uptime check to add once there is a domain.

## The parts that are decided

### 1. Security

- Headers on every response (middleware in the API, so they also apply without Caddy):
  `Content-Security-Policy` per architecture.md §5 (`default-src 'self'`; `img-src 'self' data: https://static-cdn.jtvnw.net
  https://clips-media-assets2.twitch.tv https://cdn.discordapp.com`; Twitch clip embeds as `frame-src` only if the
  clip preview uses an iframe; `connect-src 'self'` plus `wss:` for SignalR on the same host; `frame-ancestors 'none'`),
  `X-Content-Type-Options: nosniff`, `Referrer-Policy: strict-origin-when-cross-origin`, `Permissions-Policy` that
  turns off camera, microphone and geolocation. HSTS in Production only.
- Rate limits: sign-in and OAuth callback endpoints per IP (in addition to the existing Discord post limit).
- ASVS level 2: a checklist file `docs/security/asvs-l2.md` with each relevant requirement, where it is met, or why it
  does not apply. Gaps found are fixed in this phase or listed as an open decision.

### 2. Accessibility

- `@axe-core/playwright` test that visits every route with fixtures and fails on serious or critical violations.
- Keyboard walkthrough recorded in `docs/accessibility.md` (tab order, focus visible, modals trap and return focus,
  shortcuts S, G and `/`).

### 3. Performance

- `EXPLAIN ANALYZE` for the analytics queries against a seeded database with a year of samples; results and any
  added indexes recorded in `docs/database.md`.
- Routes lazy-loaded with `React.lazy`; a bundle budget checked in CI (initial JS under 250 kB gzip; the builder
  measures the current size first and sets the budget just above the result if it is already lower).

### 4. Production package

- `Dockerfile`, `.dockerignore`, `docker-compose.prod.yml`, `Caddyfile`, `.env.production.example`.
- `docs/deploy.md`: from an empty VPS to a running hub (Docker install, `.env`, DNS, first start, Twitch and Discord
  redirect URLs for the domain, backups, restore, updating).
- Proven locally: `docker compose -f docker-compose.prod.yml up` on `https://localhost` signs in and shows the hub.

### 5. Retention and Delete workspace

- A daily retention job (same hosted-service pattern as the other jobs) for the table in database.md §6. Notifications
  already expire after 90 days; the job takes over the rest.
- Delete workspace in Settings → Account → Danger zone, as the prototype shows it. **Owner's decision (4 Dec 2026):
  everything is let go.** All hub data and uploaded clips (`media` volume) are deleted, the Twitch token is revoked,
  TC Bot leaves the Discord server, and the user is signed out. The next sign-in starts the first-run setup. Nothing
  changes on Twitch or Discord themselves.
- Claude's calls: only the Owner role sees and can use it; the confirmation asks to type the workspace name; the
  delete runs in one transaction for the database, then revokes and leaves (failures there are logged, not shown,
  because the data is already gone).
- Backups are kept: a deleted workspace can be restored from last night's backup. The deploy guide says so.

### 6. Release

- Version 1.0.0 in the API and the SPA, `CHANGELOG.md` with the phases, tag `v1.0.0` and a GitHub release after the
  PR is merged.

## Other calls made while writing this (Claude's, open to correction)

- Backups stay on the server for now; an off-server copy needs a storage provider and is a step in the deploy guide.
- The retention periods are the ones in database.md §6 (D17).
- The v1.0.0 tag and GitHub release are made after the PR is merged.

## Left to the builder

- Exact CSP sources after checking what the built app actually loads (the sprite, fonts, clip previews, avatars).
- Which analytics queries need indexes (the plans decide).
- Cron mechanism inside the backup container.
- The order of work on the branch.
