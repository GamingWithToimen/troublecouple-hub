# Phase 1 (Foundations) Implementation Plan

> Executed inline (superpowers:executing-plans). One slice = one pull request, stacked on the previous slice. Stop after the phase for review.

**Goal:** an empty but real app that looks exactly like the prototype's shell (`development-roadmap.md` §2 Phase 1).

**Spec:** `docs/architecture.md`, `docs/database.md`, `docs/design-analysis.md`, `docs/open-decisions.md`, prototype in `troublecouple-hub-design/`.

**Tech:** .NET 10, ASP.NET Core, EF Core 10 + Npgsql, PostgreSQL 17, xUnit + Testcontainers, React 19 + TypeScript + Vite + Tailwind v4, React Router v7, TanStack Query v5, Vitest + Testing Library, Playwright, Docker Compose, GitHub Actions.

## Global constraints

- No secrets in the repo or in frontend code; `.env.example` holds names only; gitleaks runs in CI.
- Business logic stays out of controllers; everything is wired through dependency injection.
- `Directory.Build.props`: nullable enabled, warnings as errors, analyzers on.
- Database naming: `snake_case`; timestamps `timestamptz` UTC; ids UUID v7 generated in .NET.
- Visual source of truth is the prototype. Class names and CSS from `app.css` are kept so reviewers can compare one-to-one.

## Decisions taken while planning (rulings)

- **Six `src` projects, not five.** The roadmap says "five projects" but `architecture.md` §5 lists six (Domain, Application, Infrastructure, Integrations.Twitch, Integrations.Discord, Api). The architecture is the more detailed source; six it is.
- **Prototype CSS is ported, not rewritten.** Tokens live in `web/src/styles/tokens.css` with Tailwind v4 `@theme`; the prototype's component styles are ported into `web/src/styles/components.css` inside `@layer components` with the same class names. This guarantees visual parity; Tailwind utilities are used for page-level layout. Recorded as ADR-009.
- **Icons come from the prototype sprite**, ported as an `<Icon name>` React component, instead of `lucide-react`. The sprite is Lucide-style but not identical; parity wins. Recorded in ADR-009.
- **Prototype-only controls are dropped**: the device bar, "Preview live state", sample-data toasts.

## Slices

| # | Slice | Deliverable | Tests |
|---|---|---|---|
| 1 | Repository skeleton | `server/` solution (6 src + 4 test projects), `web/` Vite app, `docker-compose.yml` (+ override), `.env.example`, `.editorconfig`, `Directory.Build.props`, `Makefile` + `dev.ps1`, README | `dotnet build`, `dotnet test` (smoke), `npm run build`, `npm test` (smoke) |
| 2 | CI | `.github/workflows/ci.yml`: build, ESLint, `dotnet format --verify-no-changes`, unit + integration tests (Testcontainers), gitleaks, `dotnet list package --vulnerable`, `npm audit` | CI green on the PR |
| 3 | Database baseline | `AppDbContext` (Identity with `Guid` keys, `IDataProtectionKeyContext`), snake_case convention, `AuditableEntity` timestamps interceptor, UUID v7 ids, `workspace` table + seed row, first migration, health checks `/health/live` and `/health/ready`, dev auto-migrate | Domain/Application unit tests for the interceptor; Api integration tests with Testcontainers: migrations apply, workspace row exists, health endpoints |
| 4 | Design tokens and base styles | `tokens.css` (`@theme`), accent/OLED/density variants, fonts (Inter + Sora), base styles, reduced motion; `usePreferences` hook applying `data-accent`/`data-bg`/`data-density` | Vitest: preference hook sets the attributes |
| 5 | UI primitives + Design system page | `components/ui/*` (Button, Icon, Badge, Tag, Avatar, AvatarStack, Card, CardHeader, TextField, Select, Switch, Checkbox, Stepper, SegmentedControl, Tabs, Menu, Tooltip, Modal, Toast, EmptyState, Skeleton, Spinner, Alert) and `/design-system` rebuilt in React | Vitest per primitive (states, a11y labels); Playwright visual comparison against the prototype's `#design-system` at 1440/900/390 |
| 6 | AppShell | Sidebar (full, rail, drawer), TopBar, MobileTabBar, routing with all pages as placeholders, container-query breakpoints, collapse persisted locally (server persistence comes in Phase 2) | Vitest: nav, collapse, drawer; Playwright visual snapshots of the empty shell at 1440/900/390 compared with the prototype shell |

**Exit:** Playwright visual snapshots of the design system page and the empty shell at 1440, 900 and 390 px match the prototype within the agreed tolerance (proposal: ≤ 2 % differing pixels per screenshot, recorded in `web/e2e/README.md`).
