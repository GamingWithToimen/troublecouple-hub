# TroubleCouple Hub: development roadmap

Status: proposal for review · Phase 1 · 28 Nov 2026

The build happens in small, reviewable slices. Each phase ends with something you can click through and approve. Nothing starts until this plan and the decisions in `open-decisions.md` are approved.

## 1. Working agreements

- **One slice = one pull request**, ideally under ~600 changed lines (generated files excluded). Each PR has: what changed, screenshots against the prototype for UI work, tests, and any migration.
- **Definition of done for a slice:** matches the prototype at desktop, tablet and phone widths; loading, empty and error states present; keyboard and screen-reader labels as in the prototype; server-side validation and authorization; unit + integration tests; Playwright test for the main flow; no new warnings; docs/ADR updated if a decision changed.
- **No feature outside the design and this plan.** If something is missing (a form, a state), it goes to `open-decisions.md` first.
- **Branching:** trunk-based with short-lived branches, Conventional Commits, squash merge. CI must be green.
- **Secrets:** `.env.example` only; gitleaks in pre-commit and CI.

## 2. Phases

### Phase 0: Approval (now)

- Review `design-analysis.md`, `architecture.md`, `database.md`, `api.md`, `integrations.md`, this roadmap.
- Decide the items in `open-decisions.md`.
- Create the GitHub repository and attach it to this project.

### Phase 1: Foundations

Goal: an empty but real app that looks exactly like the prototype's shell.

1. Repository skeleton: `server/` solution with the five projects and four test projects, `web/` Vite app, `docker-compose.yml`, `.env.example`, `.gitignore`, `.editorconfig`, `Directory.Build.props`, README with `make up`.
2. CI (GitHub Actions): build, lint (ESLint, `dotnet format --verify-no-changes`), unit tests, integration tests with Testcontainers, gitleaks, dependency audit.
3. Database baseline: `AppDbContext`, naming convention, interceptors, first migration (workspace, Identity tables, data protection keys), health checks.
4. Design tokens (`tokens.css` with `@theme`), fonts, base styles, reduced motion, accent/OLED/density switches.
5. UI primitives (`components/ui`) and the **Design system page** rebuilt in React, compared side by side with the prototype's `#design-system`. This page becomes the visual regression reference.
6. AppShell: sidebar (full, rail, drawer), top bar, mobile tab bar, routing with all pages as placeholders, container-query breakpoints.

Exit: Playwright visual snapshots of the design system page and the empty shell at 1440, 900 and 390 px match the prototype within an agreed tolerance.

### Phase 2: Foundation completion (added 28 Nov 2026)

Added at the owner's request after Phase 1; the original Phase 2 and every later phase moved up by one.

1. Global exception handling: unhandled exceptions and unknown `/api` routes return RFC 7807 problems with a trace id and no internal details.
2. Structured logging with the built-in JSON console formatter (no Serilog dependency) and an `X-Correlation-Id` per request in every log entry.
3. First real endpoint `GET /api/workspace` through the Application layer (`IAppDbContext`, `WorkspaceService`), so the frontend talks to the backend and the backend reads PostgreSQL.
4. Frontend API client (same origin, ProblemDetails → `ApiError`, HTML from a misconfigured proxy is an error) and TanStack Query.
5. Overview dashboard in the prototype's layout with honest empty states (Twitch and Discord are not connected yet).
6. Development README with database setup.

Exit: the Overview greets the workspace loaded from PostgreSQL through the API in the Docker Compose stack; no Twitch or Discord integration.

### Phase 3: Sign-in, team and settings basics

1. Twitch sign-in with the shared `troublecouple` account (D2c): only the configured channel user id may sign in, broadcaster scopes granted in the same step; session endpoint, antiforgery, logout.
2. Sign-in page + first-run setup checklist (Twitch done; Discord step shows "Connect" but is wired in Phase 7; invite co-host).
3. Team: invitations, roles, permission policies, moderator areas; Account tab Team list.
4. Settings: Profile (with avatar upload), Appearance (persisted per user), Notifications matrix (stored; delivery comes in Phase 10).
5. Audit log infrastructure.

Exit: signing in with the troublecouple account works; any other Twitch account is refused.

### Phase 4: Twitch connection and Stream Management

1. Integrations module: `integrations` table, Data Protection token storage, Connect Twitch flow (permissions → OAuth → waiting → success/failure), disconnect, hourly validation, integration status in shell, Settings → Integrations cards.
2. Categories search + cache.
3. Streams domain (state machine, validation) + API + outbox + Twitch schedule sync.
4. Stream Management page: calendar, detail panel, upcoming table, list view, stream form modal (create, edit, duplicate, reschedule, publish, cancel, delete with Undo), sync status, Twitch-disconnected banner.
5. Overview: offline console (next stream, countdown), Next stream card in the sidebar, nav badge for drafts.

Exit: a stream scheduled in the hub appears on the real Twitch schedule; editing and deleting update it; a Twitch outage keeps the change and retries.

### Phase 5: Live data and Analytics

1. EventSub WebSocket service with reconciliation; live poller; per-minute samples; `stream_stats` at stream end; daily snapshots.
2. SignalR hub + client; live console (viewers, chat/min, new follows), LIVE badge.
3. Analytics API (summary, streams, categories, best streams, growth) and page with the ported LineChart, KpiTile, Sparkline, BarList, Heatmap; range switch with shimmer; Copy CSV.
4. Overview: 7-day KPIs and viewer chart.
5. Retention, avg watch time and heatmap according to decision D9.
6. **Added (D27):** CSV import of past stream stats from the Twitch Creator Dashboard export (B11): the export is per day (D28): a day's numbers go to its one stream (a restarted stream with the same title is joined first), otherwise the day becomes an ended stream with its stats.

Exit: after one real stream, Overview and Analytics show its numbers; going live updates the console within a minute without reload.

### Phase 6: Content & Clips

1. Clip and highlight sync jobs, view refresh, hub status workflow.
2. Clips page: filters in the URL, grid/list, result count, empty state, preview modal (status change, copy link).
3. Recent clips on the Overview, nav badge for clips to review, notification on new clip.

Exit: a clip made on Twitch shows up in the hub within 5 minutes.

### Phase 7: Discord

1. Connect Discord (OAuth guilds → choose server → bot install → waiting/success), disconnect.
2. Bot hosted service: gateway, caches (guild, channels, roles), counters, daily stats, restart, status.
3. Discord page: server header, channels, recent messages, roles, TC Bot card and modules.
4. Stream notifications: settings, template validation, live preview, Send test; go-live alert on `stream.online`; schedule post; clip feed; raid alert.
5. Announcement modal (Create menu and Overview quick action).
6. Overview Discord activity card; Discord-not-connected states.
7. Moderation tools settings applied to Discord (per decision D11).

Exit: going live posts the alert in #announcements with the configured mention; announcements post from the hub.

Status (29 Nov 2026): built on branch `phase-7/discord` (plan `docs/superpowers/plans/2026-11-29-phase-7-discord.md`, ADR-013, D32). The go-live alert defaults to #live-now (B6).

### Phase 8: Community and moderation

1. Community members: build from followers, subs, VIPs, mods, bans (Twitch) and guild members (Discord); identity linking per decision D7.
2. Members table, role filter, search, member drawer (stats, recent activity, private notes, VIP, timeout, ban with reason, unban), CSV export.
3. Twitch AutoMod queue: hold events, allow/deny, expiry, nav badge, realtime updates.
4. Activity feed (follows, subs, gifts, raids, Discord joins) with realtime updates.
5. Community KPIs and moderation tiles.
6. Community events (create, Discord scheduled event), Overview upcoming events.

Exit: held messages can be allowed/denied from the hub and the result is visible on Twitch.

Status (30 Nov 2026): built on branch `phase-8/community` (plan `docs/superpowers/plans/2026-11-29-phase-8-community.md`, ADR-014). The owner's exit check (hold, allow, deny in real Twitch chat) is still to do.

### Phase 9: Gaming sessions

1. Sessions domain (capacity, waitlist promotion, concurrency) with thorough unit tests.
2. API + Sessions page (hero, cards, tabs, past table), session form, detail modal, join button states with Undo.
3. Discord post with Join/Leave buttons, live slot updates, 30-minute reminder, waitlist promotion DM.
4. Sessions on the stream calendar.
5. Past session result/MVP per decision D12.

Exit: a community member can join from Discord and appears in the hub instantly.

Status (1 Dec 2026): built on `phase-9/sessions` (ADR-015), with two owner requests from 30 Nov 2026: the Phase 8 review follow-ups, and Discord roles created, edited and deleted from the hub. Waiting for the owner's exit check in Discord.

### Phase 9b: VODs and AI clip suggestions

Owner request 30 Nov 2026; planned separately before it starts.

### Phase 10: Notifications and search

1. In-app notifications (bell, unread dot, mark all read) with realtime delivery.
2. Delivery by Discord DM according to the matrix and quiet hours; weekly performance report in-app / DM. Email column disabled (D18b).
3. Global search (`/`, Enter opens first result) over pages, streams, clips, members, sessions.
4. Keyboard shortcuts S and G; shortcuts toast.

Status (2 Dec 2026): built on `phase-10/notifications-search` (ADR-016, D33, D34). Waiting for the owner's exit check.

### Phase 10b: StreamElements (cancelled)

Cancelled on 4 Dec 2026: the owner has no use for StreamElements, so the card and provider were removed (D4b, changed).

### Phase 11: Hardening and release (built 4 Dec 2026)

Status: security headers and CSP, sign-in rate limit, ASVS L2 checklist (`docs/security/asvs-l2.md`), axe and keyboard
tests on every page (`docs/accessibility.md`), lazy routes with a bundle budget in CI, query plans (`docs/database.md`),
retention jobs, Delete workspace, the production image, `docker-compose.prod.yml` with Caddy, nightly backups and a
restore test, and the deploy guide (`docs/deploy.md`). Deploying to a server waits for the hosting choice (D1).

1. Security review (OWASP ASVS level 2 checklist), CSP, headers, rate limits, dependency audit, secret scan.
2. Accessibility pass (axe in Playwright, keyboard walkthrough, contrast already defined in tokens).
3. Performance: query plans for analytics, bundle size check, lazy routes.
4. Production compose file, reverse proxy with TLS, backups and a tested restore, monitoring of health endpoints.
5. Data retention jobs. Delete workspace end-to-end.
6. Release v1.0.

Phases 7 and 8 can swap order if you want Discord earlier. Phases 4 → 5 → 6 must stay in order because analytics and clips depend on the Twitch connection.

## 3. Testing strategy

| Layer | Tool | What we test | Runs |
|---|---|---|---|
| Domain | xUnit | Stream state machine, session capacity/waitlist, tag rules, template variable validation, delta and nice-number maths | Every commit, < 5 s |
| Application | xUnit + fakes (`IClock`, `ITwitchApi`, `IDiscordGateway`, in-memory outbox) | Use cases: create stream writes outbox, publish draft, join full session → waitlist, allow held message calls Twitch, permission checks | Every commit |
| Persistence + API | xUnit + `WebApplicationFactory` + **Testcontainers PostgreSQL** | Real migrations, constraints, concurrency (two simultaneous joins), endpoints with auth cookies, ProblemDetails shape, authorization per role | Every PR |
| Integrations | xUnit + WireMock.Net, Twitch CLI mock/EventSub trigger | Helix request/response mapping, token refresh, retry behaviour, EventSub message parsing and dedupe, embed rendering | Every PR |
| Frontend units | **Vitest** + Testing Library + MSW (prototype sample data) | Formatters, date conversion, chart scale, zod schemas (same error texts as the prototype), components' states (Button loading, JoinButton four states, Badge tones), hooks | Every commit |
| End-to-end | **Playwright** against compose stack with Twitch mock and seeded data | Sign-in (mocked OAuth), schedule/edit/delete stream with Undo, join/leave session, filter clips, mod queue allow/deny, settings persistence, keyboard shortcuts | Every PR (smoke) and nightly (full) |
| Visual | Playwright screenshots at 1440 / 900 / 390 px | Each page and the design system page compared with baselines approved against the prototype | Every PR touching `web/` |
| Accessibility | `@axe-core/playwright` | No serious violations on every page | Nightly |
| Contract | OpenAPI diff in CI | Breaking API changes flagged; generated TS types must be up to date | Every PR |

Coverage target: meaningful coverage of Domain and Application (≥ 80 % lines there), not a global percentage. Every bug fix starts with a failing test.

## 4. Environments

| Environment | Purpose | Data |
|---|---|---|
| Local (compose) | Development | Seeded prototype sample data, Twitch mock or own dev app |
| CI | Automated tests | Testcontainers, mocks only |
| Production | You two + mods | Real Twitch channel and Discord server |

A separate staging environment is optional for a private app; a test Discord server and a test Twitch account cover manual checks (decision D1).

## 5. Rough size

Each phase is roughly 1–2 weeks of focused work for one developer, Phase 1 and Phase 8 at the upper end. Phases 3–6 make the hub useful for streaming on their own; Discord, community and sessions follow.
