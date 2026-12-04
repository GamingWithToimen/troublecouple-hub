# TroubleCouple Hub: architecture

Status: proposal for review · Phase 1 · 28 Nov 2026
Related: `design-analysis.md`, `database.md`, `api.md`, `integrations.md`, `development-roadmap.md`, `open-decisions.md`

## 1. Context and goals

TroubleCouple Hub is a **private** control room for one Twitch channel (`troublecouple`) and one Discord server (TroubleCouple Clubhouse). Users are a small team: the owner (Tijme), the co-host (co-owner) and a few invited moderators. Community members never sign in to the hub; they interact through Twitch and Discord.

Quality goals, in order:

1. **Matches the prototype.** The prototype (v1.1) and its design system page are the visual source of truth. No redesign.
2. **Secure by default.** Platform tokens and secrets never reach the browser or the repository.
3. **Reliable sync.** A Twitch or Discord outage never loses a change; it is retried and visible.
4. **Simple to run.** One `docker compose up` for development; small enough to self-host.
5. **Maintainable.** Feature-oriented code, business logic outside controllers, tests at every layer.

Non-goals for v1: multi-channel / multi-tenant SaaS, light theme, Kick, a public community page.

## 2. Solution overview

A **modular monolith**: one ASP.NET Core host that serves the REST API and SignalR and runs the background services (Twitch EventSub listener, viewer poller, clip sync, Discord bot, job scheduler, outbox processor). One PostgreSQL database. A React SPA served as static files.

```
                    ┌──────────────────────── Browser ────────────────────────┐
                    │ React + TS + Vite + Tailwind SPA                        │
                    │ TanStack Query (REST) · SignalR client (live updates)   │
                    └───────────────┬───────────────────────────┬─────────────┘
                         HTTPS, cookie auth              wss /hubs/live
                    ┌───────────────▼───────────────────────────▼─────────────┐
                    │ TroubleCouple.Api (ASP.NET Core)                         │
                    │  Controllers → Application services → Domain             │
                    │  SignalR LiveHub · Identity + Twitch/Discord OAuth       │
                    │  ─────────────── Background (IHostedService) ─────────── │
                    │  EventSub WebSocket client · Live viewer poller          │
                    │  Clip/follower sync · Discord bot (gateway)              │
                    │  Outbox processor · Scheduled jobs (reminders, rollups)  │
                    └───────┬───────────────────────┬──────────────────┬──────┘
                            │ EF Core (Npgsql)      │ HTTPS            │ wss
                    ┌───────▼───────┐       ┌───────▼───────┐   ┌──────▼──────┐
                    │ PostgreSQL    │       │ Twitch Helix  │   │ Discord     │
                    │ app data,     │       │ + OAuth       │   │ gateway +   │
                    │ samples, jobs │       │ + EventSub WS │   │ REST + OAuth│
                    └───────────────┘       └───────────────┘   └─────────────┘
```

### Why a modular monolith (ADR-001)

- Two to five users, one channel. Throughput is tiny; operational simplicity wins.
- SignalR, the bot and the pollers share one process, so pushing a live event to the browser is an in-process call. No message broker, no Redis backplane.
- Module boundaries (Streams, Clips, Community, Discord, Sessions, Analytics, Integrations, Identity) are kept in code so the background services can move to a separate `Worker` host later without rewriting. The split would need a backplane for SignalR (PostgreSQL `LISTEN/NOTIFY` or Redis); not needed now.

### Why EventSub over WebSocket, not webhooks (ADR-002)

- WebSocket transport needs **no public HTTPS endpoint**, so development and a home-server deployment work without tunnels, and there is no webhook signature endpoint to protect.
- It uses the broadcaster's user token, which we hold anyway.
- Trade-off: only one process may own the connection, and missed events during a disconnect are not replayed. Mitigation: on reconnect, reconcile via Helix (current stream status, recent followers, AutoMod state).
- If we later deploy with a public URL, the transport can switch to webhooks behind the same `ITwitchEventSource` interface.

### Why a transactional outbox for platform writes (ADR-003)

Every change that must reach Twitch or Discord (schedule segment, go-live post, announcement, role change, scheduled event) is saved in the same database transaction as an `outbox_messages` row. The outbox processor delivers it with retries and exponential backoff and records the result. The UI shows the sync status. This is how "Your changes are kept, try again" in the prototype becomes true.

## 3. Technology choices

| Area | Choice | Notes |
|---|---|---|
| Runtime | .NET 10 (LTS), C# 14 | LTS until Nov 2028 |
| Web | ASP.NET Core Web API, controllers | Thin controllers; `ProblemDetails` everywhere |
| Realtime | ASP.NET Core SignalR | One hub `/hubs/live`, groups per topic |
| Data | EF Core 10 + Npgsql, PostgreSQL 17 | Migrations in the Infrastructure project; snake_case naming convention |
| Auth | ASP.NET Core Identity (external logins only) + `AspNet.Security.OAuth.Twitch` / `.Discord` | Cookie session; see §6 |
| Validation | FluentValidation | Same rules as the frontend zod schemas |
| Jobs | Quartz.NET with PostgreSQL job store | Session reminders, rollups, snapshots, clip sync schedule |
| Twitch client | Typed `HttpClient` written by us (thin) + Polly via `Microsoft.Extensions.Http.Resilience` | Avoids a heavy third-party SDK; only the ~25 endpoints we use |
| Discord | Discord.Net (gateway + REST) | Mature, supports interactions/components |
| Secrets at rest | ASP.NET Core Data Protection, keys persisted in PostgreSQL, key ring encrypted with a certificate or key from env | Encrypts OAuth tokens |
| Logging | Serilog → console (JSON) | Correlation id per request; no tokens in logs |
| Frontend | React 19, TypeScript (strict), Vite, Tailwind CSS v4 | Tailwind v4 is CSS-first: tokens mapped with `@theme`, container queries built in |
| Routing / data | React Router v7 (library mode), TanStack Query v5 | |
| Forms | react-hook-form + zod | |
| Icons | lucide-react | Matches the prototype sprite names |
| Charts | Port of the prototype's own SVG `lineChart()` into a React component | Guarantees visual parity; no chart library needed |
| Dates | date-fns + date-fns-tz | Europe/Amsterdam display, UTC on the wire |
| API types | `openapi-typescript` generated from the API's OpenAPI document | Single source of truth for DTOs |
| Tests | xUnit, FluentAssertions-style assertions (Shouldly or AwesomeAssertions), Testcontainers (PostgreSQL), WireMock.Net; Vitest + Testing Library + MSW; Playwright | See `development-roadmap.md` §Testing |

Note on the handoff's `tailwind.config.ts` excerpt: it is Tailwind v3 syntax. With v4 the same mapping lives in `src/styles/tokens.css` under `@theme`, and the container-queries plugin is no longer needed (decision D14 if you prefer v3).

## 4. Frontend structure

Feature-first. A page owns its components, hooks, API calls and schemas. Only genuinely shared pieces live under `components/`. Server state lives in TanStack Query; the only global client state is session, preferences and the toast queue.

```
web/
  index.html
  vite.config.ts
  playwright.config.ts
  src/
    main.tsx                     # entry, providers
    app/
      router.tsx                 # routes, auth guard, permission guard, lazy pages
      providers.tsx              # QueryClient, Auth, Preferences, Toast, SignalR
      AppShell.tsx
      RouteError.tsx, NotFound.tsx
    styles/
      tokens.css                 # CSS variables + @theme mapping, accent/OLED/density variants
      globals.css                # base layer, fonts, reduced motion
    components/
      ui/                        # Button, Icon, Badge, Tag, Avatar, AvatarStack, Card, CardHeader,
                                 # TextField, TextArea, Select, Switch, Checkbox, RadioCard, Stepper,
                                 # SegmentedControl, Tabs, Menu, Tooltip, Modal, Drawer, Toast,
                                 # EmptyState, Skeleton, Spinner, Alert
      layout/                    # Sidebar, NavItem, IntegrationStatusPills, NextStreamCard, TopBar,
                                 # GlobalSearch, QuickActionsMenu, NotificationsMenu, AccountMenu,
                                 # MobileTabBar, PageHeader, IntegrationBanner
      data/                      # KpiTile, Sparkline, LineChart, BarList, Heatmap, DataTable
      media/                     # GameArt, MediaCard
    features/
      auth/                      # SignInPage, SetupChecklist, useSession, api.ts
      overview/                  # OverviewPage, StreamStatusConsole, QuickActions, DiscordActivityCard, EventRow
      streams/                   # StreamsPage, StreamCalendar, CalendarEventChip, StreamDetailPanel,
                                 # StreamsTable, StreamFormModal, TagInput, api.ts, schemas.ts
      clips/                     # ClipsPage, ClipFilters, ClipPreviewModal, useClipFilters, api.ts
      community/                 # CommunityPage, MembersTable, MemberDrawer, ModQueue, ActivityFeed,
                                 # EventTile, EventFormModal, api.ts, schemas.ts
      discord/                   # DiscordPage, ServerHeader, NotificationSettings, DiscordMessagePreview,
                                 # BotStatusCard, ChannelList, MessageFeed, RoleList, ModerationTools,
                                 # AnnouncementModal, api.ts, schemas.ts
      sessions/                  # SessionsPage, SessionHero, GameCard, JoinButton, SlotsBar,
                                 # SessionDetailModal, SessionFormModal, GamePicker, api.ts, schemas.ts
      analytics/                 # AnalyticsPage, RangeSwitch, RetentionChart, CategoryBars,
                                 # GrowthChart, BestStreamsTable, AudienceHeatmap, api.ts
      settings/                  # SettingsPage, tabs/{Profile,Integrations,Notifications,Appearance,Account},
                                 # IntegrationCard, ConnectFlowModal, DisconnectModal, NotificationMatrix,
                                 # TeamList, DeleteWorkspaceModal
      search/                    # useGlobalSearch
      notifications/             # useNotifications
      design-system/             # DesignSystemPage (dev-only route)
    lib/
      api/client.ts              # fetch wrapper: credentials, antiforgery header, ProblemDetails → field errors
      api/generated/schema.d.ts  # openapi-typescript output (generated, committed)
      realtime.ts                # SignalR connection + query invalidation
      format.ts                  # 8,412 · 8.4K · Sat 28 Nov · 20:00 · 3h 30m
      dates.ts                   # Europe/Amsterdam ↔ UTC
      chartScale.ts              # nice-number ticks
      gameArt.ts                 # deterministic art generator (ported)
      hotkeys.ts
    hooks/                       # useDebounce, useContainerSize, useLocalPreference, useHotkey
    test/                        # Vitest setup, MSW handlers seeded with the prototype's sample data
  e2e/                           # Playwright specs + visual baselines
```

Rules:

- Components are presentational where possible; data fetching sits in `features/*/api.ts` hooks (`useStreams`, `useCreateStream`).
- No secrets, client ids or tokens in frontend code or `VITE_*` variables. The SPA only knows its own API origin.
- Styling uses Tailwind utilities that resolve to the token variables. Class names mirror the prototype where that helps reviewers compare.
- Every page component handles its loading, empty and error states with the shared `Skeleton`, `EmptyState` and `Alert`.

## 5. Backend structure

Clean-architecture layering with feature folders inside each layer. Dependencies point inward: Api → Application → Domain; Infrastructure implements Application interfaces.

```
server/
  TroubleCouple.sln
  Directory.Build.props            # nullable, warnings as errors, analyzers
  src/
    TroubleCouple.Domain/          # entities, value objects, enums, domain rules; no EF, no HTTP
      Streams/  Stream.cs, StreamStatus.cs (state machine: Publish, Cancel, MarkLive, End)
      Sessions/ GamingSession.cs (Join, Leave, waitlist promotion, capacity rules)
      Clips/ Community/ Discord/ Events/ Integrations/ Notifications/ Common/
    TroubleCouple.Application/     # use cases; depends on Domain only
      Abstractions/                # IAppDbContext, IClock, ICurrentUser, ITwitchApi, IDiscordGateway,
                                   # IOutbox, INotifier, IRealtimePublisher, IEmailSender
      Streams/                     # StreamService, DTOs, validators, mapping
      Clips/ Community/ Discord/ Sessions/ Analytics/ Integrations/ Search/ Notifications/ Me/ Team/
      Common/                      # Result<T>, paging, errors, authorization permissions
    TroubleCouple.Infrastructure/  # EF Core, migrations, Data Protection, email, jobs
      Persistence/                 # AppDbContext, configurations, migrations, interceptors (audit, soft delete)
      Outbox/                      # OutboxWriter, OutboxProcessor (hosted)
      Jobs/                        # Quartz jobs: SessionReminder, DailyRollup, GrowthSnapshot, ClipSync
      Security/                    # TokenProtector (Data Protection), key ring setup
      Email/                       # SmtpEmailSender
    TroubleCouple.Integrations.Twitch/   # Helix client, OAuth token refresh, EventSub WebSocket client,
                                         # LiveViewerPoller, event handlers → Application commands
    TroubleCouple.Integrations.Discord/  # Discord.Net bot host, gateway handlers, REST wrappers,
                                         # component interactions (session Join buttons), embed builder
    TroubleCouple.Api/             # composition root
      Program.cs                   # DI, auth, CORS (dev only), rate limiting, OpenAPI, health checks
      Controllers/                 # one per feature, map HTTP ↔ Application services
      Hubs/LiveHub.cs              # SignalR
      Auth/                        # Twitch/Discord external login, invite check, permission policies
      Middleware/                  # correlation id, security headers, exception → ProblemDetails
  tests/
    TroubleCouple.Domain.Tests/
    TroubleCouple.Application.Tests/
    TroubleCouple.Integrations.Tests/    # Twitch/Discord clients against WireMock.Net and Twitch CLI mock
    TroubleCouple.Api.IntegrationTests/  # WebApplicationFactory + Testcontainers PostgreSQL
```

Principles applied:

- **Controllers stay thin:** bind, authorize, call one application service method, map the result to HTTP. No EF queries or platform calls in controllers.
- **Dependency injection everywhere:** each module exposes `AddStreamsModule()`-style extension methods; platform clients behind interfaces so tests swap them.
- **SOLID where it pays:** single-purpose services per feature; interfaces at the boundaries (persistence, platforms, clock, current user); no speculative abstractions (no generic repository over EF, the `DbContext` is the unit of work).
- **Domain rules in the domain:** stream status transitions, session capacity/waitlist, tag rules, template variable validation are plain C# with unit tests.
- **Time:** `IClock` (`TimeProvider`) injected; everything stored as `timestamptz` UTC; workspace time zone `Europe/Amsterdam` used for "today", calendar days and rollups. UI label "CET" should read CET or CEST depending on date.

## 6. Authentication and authorization

### Identity model (decided 28 Nov: D2c, shared channel login)

**Decision:** the two of you share one hub account, signed in with the `troublecouple` Twitch account. That sign-in requests the broadcaster scopes, so it also connects the channel. Only the configured channel user id (`Bootstrap__OwnerTwitchUserId`) can sign in. "Switch account" and the "Invite your co-host" setup step are removed; password/2FA rows show "Managed on Twitch". The rest of this section describes the original recommendation and remains the path for adding moderators later.

#### Original recommendation (kept for later moderators)

- **A person signs in as themselves.** Each team member has their own hub user with an external login (Twitch, or Discord for moderators invited that way). ASP.NET Core Identity stores users, logins and roles; **no local passwords**.
- **The channel connection is separate from the person.** The Twitch broadcaster token for `troublecouple` and the Discord bot/guild connection are stored once, as workspace integrations, by whoever has the owner permission. Signing in never replaces the broadcaster token unless the person explicitly runs Connect Twitch.
- **Invite-only.** An external login is accepted only if it matches an existing user or an open invitation (Twitch username or Discord user). Everyone else gets "You don't have access to this hub". The very first sign-in bootstraps the owner, but only if the Twitch user id matches `Bootstrap__OwnerTwitchUserId` from configuration.

This conflicts with two prototype elements, both in `open-decisions.md`:

- "Switch account" (Owner ↔ Co-host in one session). Proposal: keep the menu item but make it sign out and start sign-in again, or drop it.
- Account tab "Change password" and "Two-factor authentication: authenticator app". With Twitch/Discord login, password and 2FA live at Twitch/Discord. Proposal: replace these two rows with "Signed in with Twitch as …" and a note that 2FA is managed on Twitch, or keep local password + TOTP as a second factor (more work, more attack surface).

### Session

- Cookie authentication: `HttpOnly`, `Secure`, `SameSite=Lax` (needed for the OAuth redirect back), 14-day sliding expiry, re-validated against the user's security stamp every 30 minutes so removing a team member signs them out.
- API and SPA served from the **same origin** (Vite dev proxy in development; the API serves the built SPA or a reverse proxy routes `/api` in production). No CORS in production, no tokens in `localStorage`.
- CSRF: ASP.NET Core antiforgery token issued at `GET /api/auth/session`, sent as `X-XSRF-TOKEN` on every unsafe request.
- SignalR uses the same cookie.

### Authorization

Roles: **Owner**, **Co-owner**, **Moderator**. Permission-based policies (`[Authorize(Policy = Permissions.StreamsWrite)]`) so the role → permission mapping lives in one place.

| Permission | Owner | Co-owner | Moderator (default, per-person adjustable) |
|---|---|---|---|
| View all pages | ✓ | ✓ | Only granted areas |
| Streams: create/edit/publish/delete | ✓ | ✓ | – |
| Clips: change status, share | ✓ | ✓ | If "clips" granted |
| Community: mod queue, timeout, notes | ✓ | ✓ | If "community" granted |
| Community: ban, VIP | ✓ | ✓ | Proposal: ban yes with reason, VIP no |
| Discord: settings, bot, announcements | ✓ | ✓ | If "discord" granted |
| Sessions: create/edit | ✓ | ✓ | Proposal: yes |
| Analytics | ✓ | ✓ | Proposal: no |
| Integrations connect/disconnect | ✓ | ✓ | – |
| Team: invite/remove | ✓ | ✓ (not the owner) | – |
| Delete workspace | ✓ | – | – |

The prototype shows co-owner as "Full access"; the table only reserves Delete workspace for the owner (decision D3). Moderator areas match the Team list ("Community, Discord, clips"). The frontend hides what you cannot do, but the API is the enforcement point.

## 7. Realtime

One SignalR hub, `/hubs/live`, authenticated. Server → client messages only (writes go through REST):

| Message | Trigger | Client effect |
|---|---|---|
| `liveStatusChanged` | EventSub `stream.online/offline` | Overview console, sidebar LIVE badge, next stream card |
| `liveStats` | Viewer poller each minute; chat/follow counters | Viewers, chat/min, new follows on the live console |
| `activity` | Follow, sub, gift, raid, Discord join | Community recent activity |
| `modQueueChanged` | AutoMod hold/resolve | Queue, nav badge |
| `notification` | New in-app notification | Bell dot, list |
| `integrationStatusChanged` | Token expiry, connect/disconnect | Pills, banners, Settings badge |
| `sessionChanged` | Join/leave (hub or Discord button) | Slots bar, join button |
| `syncStatusChanged` | Outbox delivered/failed | Stream sync indicator, error toast |

The client maps most messages to TanStack Query invalidations, so REST remains the single source of data.

## 8. Security requirements

- **Secrets:** never in the repo. Development uses `dotnet user-secrets` and a git-ignored `.env`; the repo ships `.env.example` with names only. Production uses environment variables or Docker secrets. `.gitignore` covers `.env*`, `appsettings.*.local.json`, `*.pfx`, `secrets/`. A pre-commit secret scan (gitleaks) runs locally and in CI.
- **Frontend:** contains no client secrets, no platform tokens, no client ids that need to be secret. All platform calls go through the API.
- **Tokens at rest:** Twitch and Discord access/refresh tokens encrypted with Data Protection (`TokenProtector`), key ring persisted to the database and protected with a key supplied by environment. Bot token only in configuration, never in the database.
- **Least privilege:** request only the Twitch scopes and Discord bot permissions listed in `integrations.md`. Show them in the connect modal (the prototype already does).
- **Input handling:** server-side validation for every command; EF parameterised queries only; Discord embeds and announcement text sanitised (strip `@everyone`/`@here` unless the mention option is chosen; `allowed_mentions` set explicitly on every bot post).
- **Output:** React escapes by default; no `dangerouslySetInnerHTML` except the Discord preview's `**bold**`, which is rendered by a tiny parser, not HTML.
- **HTTP hardening:** HTTPS only + HSTS in production; CSP (`default-src 'self'`; fonts from Google or self-hosted, images from `static-cdn.jtvnw.net`, `clips-media-assets2.twitch.tv`, `cdn.discordapp.com`); `X-Content-Type-Options`, `Referrer-Policy`, `frame-ancestors 'none'`.
- **Rate limiting:** ASP.NET Core rate limiter on auth endpoints and on write endpoints that post to Discord (announcements, test messages).
- **OAuth:** `state` + PKCE on every flow; redirect URIs fixed in configuration; scopes verified on callback.
- **Destructive actions:** confirmation in UI (as designed) and server-side checks; @everyone requires an explicit `confirmEveryone: true` flag; delete workspace requires the typed confirmation in the request body.
- **Audit log:** every moderation action, integration change, team change, announcement and deletion is written to `audit_log` with user and timestamp.
- **Privacy:** community member data (Twitch/Discord ids, names, counts, private mod notes) is only visible to the team; Export CSV is permission-gated. Retention policy for chat counters and samples (decision D17).
- **Dependencies:** Dependabot/Renovate, `dotnet list package --vulnerable` and `npm audit` in CI.
- **Logging:** never log tokens, cookies or message content beyond what the feature stores.

## 9. Configuration

Strongly typed options (`TwitchOptions`, `DiscordOptions`, `EmailOptions`, `BootstrapOptions`) bound from configuration and validated at startup (`ValidateOnStart`). Names (values never committed):

```
ConnectionStrings__Default
Twitch__ClientId, Twitch__ClientSecret, Twitch__RedirectUri
Discord__ClientId, Discord__ClientSecret, Discord__BotToken, Discord__RedirectUri
DataProtection__KeyEncryptionKey
Bootstrap__OwnerTwitchUserId
Email__SmtpHost, Email__SmtpPort, Email__User, Email__Password, Email__From
App__PublicBaseUrl, App__TimeZone=Europe/Amsterdam
```

## 10. Docker development environment

`docker compose up` starts everything needed locally. Files: `docker-compose.yml`, `docker-compose.override.yml` (dev), `.env.example`.

| Service | Image | Purpose | Ports |
|---|---|---|---|
| `db` | `postgres:17` | Database, named volume `pgdata`, healthcheck `pg_isready` | 5432 (localhost only) |
| `api` | `mcr.microsoft.com/dotnet/sdk:10.0` (dev, `dotnet watch`) / multi-stage `aspnet:10.0` (prod) | API, SignalR, background services; runs migrations on start in dev only | 5080 |
| `web` | `node:22-alpine` (dev, `vite`) | SPA with HMR; proxies `/api` and `/hubs` to `api` so cookies stay same-origin | 5173 |
| ~~`mailpit`~~ | — | Removed: no email in v1 (D18b) | — |
| `twitch-mock` (profile `mock`) | Twitch CLI `mock-api` | Offline development and integration tests without real Twitch | 8080 |

Notes:

- OAuth redirect URIs `http://localhost:5173/api/auth/...` are allowed by Twitch and Discord for development apps, and EventSub over WebSocket needs no tunnel, so no ngrok is required.
- Developers use their own Twitch/Discord **development** applications and a test Discord server; credentials go in `.env`, which is git-ignored.
- `make` (or `just`) targets: `up`, `down`, `migrate`, `seed` (loads the prototype's sample data for UI work), `test`, `e2e`.
- Production (built in Phase 11, `docs/deploy.md`): `Dockerfile` builds one image (SPA in `wwwroot`, API, EF migrations bundle) that runs as a non-root user. `docker-compose.prod.yml` runs `db`, a one-off `migrate`, `api`, `caddy` (HTTPS via Let's Encrypt, the only published ports) and `backup` (nightly `pg_dump` + media archive at 03:30, 14 daily and 8 weekly kept). `scripts/restore-test.sh` proves a backup restores. Deep links fall back to `index.html`; `/api`, `/hubs`, `/health` and missing `/assets` stay 404. Hosting target is decision D1.

## 11. Architectural decision records

ADRs live in `docs/adr/NNN-title.md` (Context, Decision, Consequences). Initial set, summarised above:

- ADR-001 Modular monolith with in-process background services
- ADR-002 Twitch EventSub over WebSocket
- ADR-003 Transactional outbox for every platform write
- ADR-004 External-login-only Identity, invite allowlist, broadcaster token stored separately from user identity
- ADR-005 Same-origin cookie auth with antiforgery, no JWT in the browser
- ADR-006 Container queries and CSS-variable tokens (Tailwind v4 `@theme`) to reproduce the prototype's responsive behaviour
- ADR-007 Port the prototype's SVG chart renderer instead of adopting a chart library
- ADR-008 Our own analytics from per-minute polling (Twitch has no historical viewer API)
- ADR-009 Port the prototype's component CSS and icon sprite
- ADR-010 Sign-in, session and token storage
- ADR-011 Outbox processor as a hosted service, backoff and the D16 Undo delay
