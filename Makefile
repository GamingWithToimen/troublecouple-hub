# Developer commands (Linux, macOS, VPS). Windows: use ./dev.ps1 <command> with the same names.
COMPOSE = docker compose

.PHONY: up down logs migrate test test-server test-web lint e2e

up:            ## Start db, api (dotnet watch) and web (Vite) in the background
	$(COMPOSE) up -d

down:          ## Stop everything (data stays in the pgdata volume)
	$(COMPOSE) down

logs:          ## Follow logs of all services
	$(COMPOSE) logs -f

migrate:       ## Apply EF Core migrations to the compose database
	$(COMPOSE) exec api sh -c "dotnet tool restore && dotnet ef database update --project src/TroubleCouple.Infrastructure --startup-project src/TroubleCouple.Api"

test: test-server test-web

test-server:   ## Unit + integration tests (integration tests start PostgreSQL with Testcontainers)
	cd server && dotnet test

test-web:      ## Frontend unit tests
	cd web && npm test

lint:          ## Formatting and lint checks, as in CI
	cd server && dotnet format --verify-no-changes
	cd web && npm run lint

e2e:           ## Playwright end-to-end and visual tests
	cd web && npx playwright test
