# Phase 11: Hardening and release Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Make the hub safe, accessible, fast and packaged for a VPS, proven locally, and release v1.0.0.

**Architecture:** Hardening lives in the existing API (middleware, rate limiter, a daily retention job, a workspace
deletion service) and web app (lazy routes, Danger zone). Production is one multi-stage image that serves API + SPA,
behind Caddy, with a backup sidecar, all in `docker-compose.prod.yml`.

**Tech Stack:** .NET 10 / ASP.NET Core, EF Core + PostgreSQL 17, React + Vite, Playwright + `@axe-core/playwright`,
Docker Compose, Caddy 2.

**Spec:** `docs/superpowers/specs/2026-12-04-phase-11-hardening-release-design.md`

## Global Constraints

- One branch `phase-11/hardening-release`, one PR; Conventional Commits; commits authored by the owner only, no trailers.
- `./dev.ps1 up` and `docker-compose.override.yml` keep working unchanged.
- CI stays green, including the visual comparison with the prototype (max 2 % differing pixels).
- No secrets or personal account names in the repo; `.env.production.example` holds placeholders only.
- CSP per architecture.md §5: `default-src 'self'`; images from `static-cdn.jtvnw.net`, `clips-media-assets2.twitch.tv`, `cdn.discordapp.com`; `frame-ancestors 'none'`. HSTS in Production only.
- Retention (database.md §6): viewer samples 13 months, moderation message text 30 days after resolution, activity_events 24 months, audit_log 24 months, notifications 90 days, soft-deleted streams 24 hours.
- Backups: nightly, 14 daily + 8 weekly, database **and** `media` volume.
- Delete workspace: permission `workspace.delete`; confirm by typing the workspace name; deletes all hub data and media, revokes the Twitch token, TC Bot leaves the guild, signs out.
- Bundle budget: initial JS ≤ 250 kB gzip (or just above the measured size if that is lower).

## Review Focus

1. **Behind Caddy every request comes from Caddy's IP:** rate limits must key on the client IP, so forwarded headers are trusted from the proxy network only. Test in Task 2.
2. **A refresh on a deep link** (`/settings/integrations`) in production must return the SPA, while an unknown `/api/...` path must still return a JSON 404, not `index.html`. Test in Task 9.
3. **Delete workspace when Twitch or Discord is down:** the data is still deleted and the user signed out; the revoke/leave failure is logged. Test in Task 8.
4. **CSP must not break real pages:** avatars, clip thumbnails, the SignalR connection and the inline SVG sprite load with the header on. Checked in Task 1 (header content) and Task 10 (production stack smoke).
5. **Retention must not touch live data:** unresolved held messages and streams soft-deleted less than 24 h ago stay. Test in Task 7.

---

### Task 1: Security headers

**Files:**
- Create: `server/src/TroubleCouple.Api/Middleware/SecurityHeadersMiddleware.cs`
- Modify: `server/src/TroubleCouple.Api/Program.cs` (register after `CorrelationIdMiddleware`; `UseHsts()` when not Development)
- Test: `server/tests/TroubleCouple.Api.IntegrationTests/SecurityHeadersTests.cs`

**Interfaces:**
- Produces: `SecurityHeadersMiddleware` (no public API besides the middleware).

- [ ] **Step 1: Create the branch** `git switch main && git pull && git switch -c phase-11/hardening-release`
- [ ] **Step 2: Write failing tests**
  - `Every_response_carries_the_security_headers`: `GET /health/live` → `X-Content-Type-Options == "nosniff"`, `Referrer-Policy == "strict-origin-when-cross-origin"`, `Permissions-Policy` contains `camera=()`, `microphone=()`, `geolocation=()`, CSP contains `default-src 'self'`, `frame-ancestors 'none'`, `img-src 'self' data: https://static-cdn.jtvnw.net https://clips-media-assets2.twitch.tv https://cdn.discordapp.com`, `connect-src 'self'`.
  - `Development_has_no_hsts`: no `Strict-Transport-Security` header in the test host.
- [ ] **Step 3: Run** `dotnet test --filter SecurityHeadersTests` → FAIL (headers missing).
- [ ] **Step 4: Implement** the middleware with `OnStarting` so headers are set on every response. Check the built app (`npm run build`, `web/dist/index.html`) for what the CSP must also allow (inline sprite styles, fonts, clip iframes) and add only what is needed; comment each source.
- [ ] **Step 5: Run** the filter → PASS; run all server tests → PASS.
- [ ] **Step 6: Commit** `feat(security): CSP and security headers`

### Task 2: Rate limit sign-in and trust the proxy

**Files:**
- Modify: `server/src/TroubleCouple.Api/Program.cs` (policy `AuthLimit`: fixed window, 20 per minute per client IP; `ForwardedHeaders` with `KnownNetworks` from config `Proxy:KnownNetwork`, default none)
- Modify: `server/src/TroubleCouple.Api/Controllers/AuthController.cs` (`[EnableRateLimiting(AuthLimit)]` on the controller)
- Test: `server/tests/TroubleCouple.Api.IntegrationTests/AuthRateLimitTests.cs`

**Interfaces:**
- Produces: `public const string AuthLimit = "auth"` on `AuthController`.

- [ ] **Step 1: Write failing tests**
  - `Sign_in_is_limited_per_ip`: 21 × `GET /api/auth/login/twitch` from one IP → the 21st is 429 with `Retry-After` and problem type `/errors/rate-limited`.
  - `Forwarded_client_ip_counts_separately_when_proxy_is_trusted`: with `Proxy:KnownNetwork` set to the test host's network, 20 requests with `X-Forwarded-For: 203.0.113.1` and 1 with `203.0.113.2` → the last is not 429.
- [ ] **Step 2: Run** → FAIL.
- [ ] **Step 3: Implement**; the existing `OnRejected` stays shared, its title becomes per policy ("Too many sign-in attempts. Wait a minute and try again." for `AuthLimit`).
- [ ] **Step 4: Run** → PASS, full server suite → PASS.
- [ ] **Step 5: Commit** `feat(security): rate limit sign-in, trust forwarded headers from the proxy`

### Task 3: ASVS level 2 checklist

**Files:**
- Create: `docs/security/asvs-l2.md`
- Modify: whatever a gap requires (each fix with its own test in the relevant test project)

- [ ] **Step 1:** Walk ASVS 4.0.3 level 2 chapters V1–V14; table columns: requirement id, applies (yes/no), where met (file or ADR), notes. Cookies (`Secure`, `HttpOnly`, `SameSite`), antiforgery, token storage (ADR-010), authorization per endpoint, logging without secrets, upload validation (D31) are checked explicitly.
- [ ] **Step 2:** Fix gaps that are small (test first); anything bigger becomes a row in `docs/open-decisions.md` with a recommendation.
- [ ] **Step 3: Run** all server and web tests → PASS.
- [ ] **Step 4: Commit** `docs(security): ASVS level 2 checklist` (+ `fix(security): …` commits per gap)

### Task 4: Accessibility checks

**Files:**
- Modify: `web/package.json` (devDependency `@axe-core/playwright`)
- Create: `web/e2e/a11y.spec.ts` (reuses the existing fixtures in `web/e2e/*-fixture.ts`)
- Create: `docs/accessibility.md`

- [ ] **Step 1: Write the test:** for each route in `web/src/app/router.tsx` (`/`, `/streams`, `/clips`, `/community`, `/discord`, `/sessions`, `/analytics`, `/settings/profile`, `/settings/integrations`, `/settings/notifications`, `/settings/appearance`, `/settings/account`, `/design-system`, `/sign-in`) plus one open modal (Create stream), `new AxeBuilder({ page }).withTags(["wcag2a","wcag2aa"]).analyze()` → no violation with impact `serious` or `critical`.
- [ ] **Step 2: Run** `npx playwright test e2e/a11y.spec.ts` → record failures.
- [ ] **Step 3: Fix** each violation in the component (not by disabling rules); re-run → PASS; visual spec still PASS.
- [ ] **Step 4:** Keyboard walkthrough written to `docs/accessibility.md` (tab order per page, focus visible, modal focus trap and return, shortcuts S, G, `/`, Escape).
- [ ] **Step 5:** Add the spec to the Playwright job in `.github/workflows/ci.yml` (it runs with `npx playwright test` already; confirm it is picked up).
- [ ] **Step 6: Commit** `test(a11y): axe on every page` (+ `fix(a11y): …`)

### Task 5: Lazy routes and bundle budget

**Files:**
- Modify: `web/src/app/router.tsx` (every page except `SignInPage` and `OverviewPage` via `React.lazy`, one `Suspense` with the existing page skeleton)
- Create: `web/scripts/check-bundle.mjs`
- Modify: `web/package.json` (`"check:bundle": "node scripts/check-bundle.mjs"`), `.github/workflows/ci.yml` (run after build)

- [ ] **Step 1:** `npm run build`, note the gzip size of the entry chunk(s) loaded by `index.html`.
- [ ] **Step 2: Write** `check-bundle.mjs`: reads `dist/index.html`, gzips every `<script type="module">` and `modulepreload` file, fails with a message if the sum exceeds `BUDGET_KB` (250, or the Step 1 size + 10 % if lower).
- [ ] **Step 3:** Convert routes to lazy; `npm run build && npm run check:bundle` → PASS and smaller than Step 1.
- [ ] **Step 4:** Unit tests (`npm test`) and visual spec → PASS (route tests may need `await findBy…`).
- [ ] **Step 5: Commit** `perf(web): lazy routes and a bundle budget`

### Task 6: Analytics query plans

**Files:**
- Create: `server/scripts/seed-year-of-samples.sql` (one year of streams + per-minute viewer samples, ~250 streams)
- Create (if a plan asks for it): migration `AnalyticsIndexes`
- Modify: `docs/database.md` (section "Query plans")

- [ ] **Step 1:** Seed a local database, enable `Logging:LogLevel:Microsoft.EntityFrameworkCore.Database.Command=Information`, call every `/api/analytics/*` endpoint, capture SQL.
- [ ] **Step 2:** `EXPLAIN (ANALYZE, BUFFERS)` each; any `Seq Scan` on `stream_viewer_samples` or `streams` with a filter gets an index via the EF model configuration + migration.
- [ ] **Step 3:** Re-run the plans; record before/after times in `docs/database.md`.
- [ ] **Step 4:** Server tests → PASS.
- [ ] **Step 5: Commit** `perf(db): indexes for analytics queries`

### Task 7: Retention job

**Files:**
- Create: `server/src/TroubleCouple.Application/Retention/RetentionService.cs`
- Create: `server/src/TroubleCouple.Infrastructure/Jobs/RetentionJobs.cs` (same pattern as `NotificationJobs`, tick 24 h, first run 5 min after start)
- Modify: `Application/DependencyInjection.cs`, `Infrastructure` job registration; move the 90-day notification delete from `NotificationJobService` into `RetentionService` (keep `NotificationJobService.Retention` constant as the source of the value)
- Test: `server/tests/TroubleCouple.Api.IntegrationTests/Retention/RetentionServiceTests.cs`

**Interfaces:**
- Produces: `public sealed class RetentionService(IAppDbContext db, TimeProvider clock) { Task<RetentionResult> RunAsync(CancellationToken ct); }`, `public sealed record RetentionResult(int Samples, int HeldTexts, int Activity, int Audit, int Notifications, int Streams)`.

- [ ] **Step 1: Write failing tests** (one per row, each with one row just past and one just inside the limit):
  - samples older than 13 months deleted, 12-month-old kept;
  - held message text erased (set to null, row kept) 30 days after resolution; unresolved message older than 30 days keeps its text;
  - activity_events and audit_log older than 24 months deleted;
  - notifications older than 90 days deleted;
  - streams soft-deleted more than 24 h ago deleted; soft-deleted 23 h ago kept.
- [ ] **Step 2: Run** → FAIL.
- [ ] **Step 3: Implement** with `ExecuteDeleteAsync` / `ExecuteUpdateAsync` per table; log the counts.
- [ ] **Step 4: Run** → PASS; full suite → PASS.
- [ ] **Step 5: Commit** `feat(retention): daily job for the retention table`

### Task 8: Delete workspace

**Files:**
- Create: `server/src/TroubleCouple.Application/Workspaces/WorkspaceDeletionService.cs`
- Modify: `server/src/TroubleCouple.Api/Controllers/WorkspaceController.cs` (`DELETE /api/workspace`, `[Authorize(Policy = Permissions.WorkspaceDelete)]`, body `DeleteWorkspaceRequest(string ConfirmName)`, signs out and returns 204)
- Modify: `web/src/features/settings/SettingsPage.tsx` (`AccountTab`: Danger zone card as in the prototype), Create: `web/src/features/settings/DeleteWorkspaceModal.tsx`, Modify: `web/src/features/settings/api.ts` (`useDeleteWorkspace()`)
- Modify: `docs/api.md`
- Test: `server/tests/TroubleCouple.Api.IntegrationTests/WorkspaceDeletionTests.cs`, `web/src/features/settings/SettingsPage.test.tsx`

**Interfaces:**
- Consumes: `ITwitchApi.RevokeAsync(string accessToken, CancellationToken)`, `IDiscordApi.LeaveGuildAsync(string guildId, CancellationToken)`, Data Protection unprotect as used by the Twitch token store, `media` path from the clip upload options (D31).
- Produces: `WorkspaceDeletionService.DeleteAsync(string confirmName, CancellationToken ct)`; throws `ValidationException` with field `confirmName` and message "Type the workspace name to confirm." when the name does not match (case-sensitive, trimmed).

- [ ] **Step 1: Write failing server tests**
  - `Wrong_name_is_refused`: 400 with field `confirmName`, nothing deleted.
  - `Without_workspace_delete_permission_is_forbidden`: moderator session → 403.
  - `Deletes_everything_revokes_and_leaves`: seeded streams, clips (with a media file), sessions, members, notifications, integrations → after 204 every table except `__EFMigrationsHistory` is empty, media directory empty, fake Twitch saw `RevokeAsync`, fake Discord saw `LeaveGuildAsync`, auth cookie cleared.
  - `Twitch_down_still_deletes`: fake Twitch throws → still 204, data gone (Review Focus 3).
  - `Next_sign_in_starts_setup`: after delete, `GET /api/me` with a new session reports setup not done.
- [ ] **Step 2: Run** → FAIL.
- [ ] **Step 3: Implement:** read tokens first, then one transaction that truncates all application tables (`TRUNCATE … RESTART IDENTITY CASCADE` over the EF model's table names, excluding the migrations history and the Data Protection key table), delete media files, then revoke and leave, each in its own try/catch with a logged warning.
- [ ] **Step 4: Run** → PASS.
- [ ] **Step 5: Write failing web test:** Account tab shows "Danger zone"; Delete opens the modal; the Delete button stays disabled until the workspace name is typed; on 204 the app navigates to `/sign-in`.
- [ ] **Step 6: Implement** the card and modal with the prototype's copy ("Delete workspace", "Removes all schedules, sessions and settings. Twitch and Discord data stay on those platforms."), hidden without `workspace.delete`. Run web tests and visual spec → PASS.
- [ ] **Step 7: Commit** `feat(workspace): delete workspace end to end`

### Task 9: Production image

**Files:**
- Create: `Dockerfile` (stages: `web` node:22 → `npm ci && npm run build`; `build` dotnet sdk:10.0 → `dotnet publish -c Release -o /app`; `final` aspnet:10.0, copy `/app` and `web/dist` to `/app/wwwroot`, `USER app`, `EXPOSE 8080`, healthcheck `curl -f http://localhost:8080/health/live` or a tiny `--health` route if curl is absent)
- Create: `.dockerignore` (`**/bin`, `**/obj`, `**/node_modules`, `web/dist`, `.env*`, `.git`, `test-results`)
- Modify: `server/src/TroubleCouple.Api/Program.cs` (`UseStaticFiles()` and `MapFallbackToFile("index.html")` only when `wwwroot/index.html` exists; the fallback excludes `/api`, `/hubs`, `/health`)
- Test: `server/tests/TroubleCouple.Api.IntegrationTests/SpaHostingTests.cs`

- [ ] **Step 1: Write failing tests** (test host with a temp `wwwroot/index.html`): `GET /settings/integrations` → 200 `text/html`; `GET /api/does-not-exist` → 404 problem+json (Review Focus 2); `GET /health/live` → 200.
- [ ] **Step 2: Run** → FAIL. **Step 3: Implement.** **Step 4: Run** → PASS.
- [ ] **Step 5:** `docker build -t troublecouple-hub:local .` → succeeds; image size noted.
- [ ] **Step 6: Commit** `build: production image serving API and SPA`

### Task 10: Production compose, Caddy, backups and restore

**Files:**
- Create: `docker-compose.prod.yml` (services `db`, `migrate` (one-off: EF migrations bundle from the image, then exits), `api` (image, `restart: unless-stopped`, healthcheck `/health/ready`, `ASPNETCORE_ENVIRONMENT=Production`, `Proxy__KnownNetwork` = the compose network), `caddy` (caddy:2, ports 80/443, `Caddyfile`, volumes `caddy-data`, `caddy-config`), `backup`; volumes `pgdata`, `media`, `backups`)
- Create: `Caddyfile` (`{$HUB_DOMAIN}` → `reverse_proxy api:8080`, `encode zstd gzip`; `/health/ready` answered 404 from outside)
- Create: `.env.production.example`
- Create: `scripts/backup.sh`, `scripts/restore.sh`, `scripts/restore-test.sh`
- Modify: `Makefile`, `dev.ps1` (`prod-up`, `prod-down`, `backup`, `restore`, `restore-test`)

- [ ] **Step 1:** `backup.sh` (runs in a postgres:17 container with `media` mounted read-only): `pg_dump -Fc` to `/backups/daily/hub-YYYY-MM-DD.dump` + `tar czf media-YYYY-MM-DD.tgz`; on Sundays copy to `/backups/weekly`; keep newest 14 daily and 8 weekly. Loop: sleep until 03:30 server time, run, repeat.
- [ ] **Step 2:** `restore.sh <date>`: stops `api`, `pg_restore --clean --if-exists`, untars media, starts `api`.
- [ ] **Step 3:** `restore-test.sh`: starts a throwaway postgres, restores the latest dump into it, compares `count(*)` per table with the live database, prints PASS/FAIL, removes the container.
- [ ] **Step 4: Smoke test locally** with `HUB_DOMAIN=localhost`: `./dev.ps1 prod-up` (after `./dev.ps1 down`), `https://localhost` loads, sign-in starts, browser console shows no CSP violations, avatars and clip thumbnails load, the live SignalR connection is open (Review Focus 4). Run `./dev.ps1 backup` then `./dev.ps1 restore-test` → PASS. `./dev.ps1 prod-down && ./dev.ps1 up` brings the dev stack back.
- [ ] **Step 5: Commit** `build: production compose with Caddy, backups and a tested restore`

### Task 11: Deploy guide and docs

**Files:**
- Create: `docs/deploy.md` (empty VPS → Docker, clone, `.env` from `.env.production.example`, DNS A record, Twitch redirect `https://<domain>/api/auth/callback/twitch`, Discord redirect, first start, backups and the off-server copy step, restore, update, external uptime check on `https://<domain>/health/live`, a deleted workspace can be restored from last night's backup)
- Modify: `README.md` (production section linking deploy.md), `docs/development-roadmap.md` (Phase 11 status), `docs/architecture.md` §8 (what was built)

- [ ] **Step 1:** Write; every command in the guide was run in Task 10 or is marked "on the server".
- [ ] **Step 2: Commit** `docs: deploy guide and Phase 11 status`

### Task 12: Version 1.0.0 and PR

**Files:**
- Modify: `web/package.json` (`"version": "1.0.0"`), `server/Directory.Build.props` (`<Version>1.0.0</Version>`, create if missing)
- Create: `CHANGELOG.md` (one section `1.0.0 – <merge date>`, a line per phase 1–11, 10b cancelled)

- [ ] **Step 1:** Full check: `./dev.ps1 lint`, `./dev.ps1 test`, `./dev.ps1 e2e` → all PASS.
- [ ] **Step 2: Commit** `chore(release): 1.0.0`, push, open the PR "Phase 11: Hardening and release" with a section per task and the checks run.
- [ ] **Step 3:** After the owner merges (or asks to merge): `git tag v1.0.0` on the merge commit, `gh release create v1.0.0 --notes-file` from the changelog section.
