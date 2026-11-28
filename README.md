# TroubleCouple Hub

A private control room for the `troublecouple` Twitch channel and the TroubleCouple Clubhouse Discord server: stream schedule, clips, community, Discord bot, gaming sessions and analytics.

Status: Phase 1 (foundations) in progress. See [`docs/development-roadmap.md`](docs/development-roadmap.md).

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
| http://localhost:5080/health/live | API liveness |

Other commands (`make <name>` or `./dev.ps1 <name>`): `down`, `logs`, `migrate`, `test`, `test-server`, `test-web`, `lint`, `e2e`.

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
