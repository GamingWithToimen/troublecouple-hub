# Developer commands (Linux, macOS, VPS). Windows: use ./dev.ps1 <command> with the same names.
COMPOSE = docker compose
PROD = docker compose -f docker-compose.prod.yml --env-file .env.production

.PHONY: up down logs migrate test test-server test-web lint e2e prod-up prod-down backup restore restore-test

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

# Production stack (docs/deploy.md)
prod-up:       ## Build the image and start db, migrate, api, caddy and backup
	$(PROD) up -d --build

prod-down:     ## Stop the production stack (volumes stay)
	$(PROD) down

backup:        ## Back up the database and media now
	$(PROD) run --rm ops /scripts/backup.sh once

restore:       ## Restore a backup: make restore DATE=2026-12-04
	@test -n "$(DATE)" || (echo "Usage: make restore DATE=yyyy-mm-dd" && exit 1)
	$(PROD) stop api
	$(PROD) run --rm ops /scripts/restore.sh $(DATE); status=$$?; $(PROD) start api; exit $$status

restore-test:  ## Restore the newest backup into a throwaway database and compare row counts
	$(PROD) run --rm ops /scripts/restore-test.sh
