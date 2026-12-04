# Deploying TroubleCouple Hub

From an empty server to a running hub with HTTPS, nightly backups and a tested restore (Phase 11). Everything runs in
Docker: one image holds the API and the built site, Caddy handles HTTPS, PostgreSQL holds the data.

Commands marked **on the server** run on the VPS over SSH. The other commands were run in the Phase 11 local smoke
test with `HUB_DOMAIN=localhost`. On Linux and macOS use `make <command>`; on Windows use `./dev.ps1 <command>`.

## 1. What you need

- A small Linux VPS (1 vCPU, 2 GB RAM and 20 GB disk is plenty) with ports 80 and 443 open.
- A domain or subdomain, for example `hub.example.com`.
- The Twitch developer application and the Discord application from development, or new production ones.
- The owner's Twitch user id (the same `Bootstrap__OwnerTwitchUserId` as in development).

## 2. Prepare the server (on the server)

```bash
curl -fsSL https://get.docker.com | sh      # Docker Engine and the compose plugin
sudo usermod -aG docker "$USER"             # then log out and in again
git clone https://github.com/<owner>/troublecouple-hub.git
cd troublecouple-hub
cp .env.production.example .env.production
```

Fill in `.env.production`. Generate the two secrets on the server:

```bash
openssl rand -base64 24   # POSTGRES_PASSWORD
openssl rand -base64 32   # DataProtection__KeyEncryptionKey
```

Keep a copy of `DataProtection__KeyEncryptionKey` and `POSTGRES_PASSWORD` in a password manager. Without the key a
restored database cannot read its Twitch and Discord tokens, and the owner has to connect both again.

## 3. DNS and platform redirects

1. Add a DNS **A record** for `HUB_DOMAIN` pointing at the server's IP address. Wait until `ping hub.example.com`
   answers with that address; Caddy needs it to get the certificate.
2. In the [Twitch developer console](https://dev.twitch.tv/console/apps), add the OAuth redirect URL
   `https://<HUB_DOMAIN>/api/auth/callback/twitch`.
3. In the [Discord developer portal](https://discord.com/developers/applications) → OAuth2, add the redirect
   `https://<HUB_DOMAIN>/api/integrations/discord/callback`.

## 4. First start

```bash
make prod-up      # on the server; ./dev.ps1 prod-up on Windows
```

This builds the image and starts, in order: `db`, `migrate` (applies the database migrations, then exits), `api`
(waits until migrate succeeded), `caddy` (waits until the API is healthy) and `backup`. Check:

```bash
docker compose -f docker-compose.prod.yml --env-file .env.production ps
curl -s https://<HUB_DOMAIN>/health/live    # Healthy
```

Open `https://<HUB_DOMAIN>`, choose **Continue with Twitch** and sign in with the channel account. The first sign-in
starts the setup; connect Discord there or later under Settings → Integrations.

## 5. Backups

The `backup` service runs every night at 03:30 (`TZ`, default Europe/Amsterdam). It writes to the `backups` volume:

- `daily/hub-YYYY-MM-DD.dump`: the whole database (`pg_dump -Fc`);
- `daily/media-YYYY-MM-DD.tgz`: the uploaded clips;
- on Sundays a copy of both in `weekly/`.

It keeps the newest 14 daily and 8 weekly backups. Take one at any time with `make backup` (`./dev.ps1 backup`).

**Copy the backups off the server.** A backup on the same disk does not survive a lost server. For example, once a
night from another machine (on that machine):

```bash
rsync -a <user>@<server>:/var/lib/docker/volumes/troublecouple-hub-prod_backups/_data/ ~/hub-backups/
```

Check that the restore works once a month (or after every update):

```bash
make restore-test   # restores the newest dump into a throwaway database and compares the row count of every table
```

It prints `PASS: 39 tables restored …` or `FAIL` with the tables that differ. Run it right after `make backup`; a
database that keeps changing after the backup differs by design.

## 6. Restore

```bash
make restore DATE=2026-12-04      # ./dev.ps1 restore -Date 2026-12-04
```

This stops the API, replaces the database and the uploaded clips with that day's backup (daily or weekly), and starts
the API again. Browsers that were signed in stay signed in, as long as their user exists in the backup.

**Undo a deleted workspace.** Settings → Account → Delete workspace empties the hub. Until the next 03:30 backup runs,
yesterday's backup still holds everything: restore it with the date of the last night. The Twitch connection was
revoked and TC Bot left the Discord server, so connect both again under Settings → Integrations after the restore.

## 7. Update to a new version (on the server)

```bash
cd troublecouple-hub
make backup
git pull
make prod-up      # rebuilds the image, runs new migrations, restarts the API
```

`index.html` is never cached and the built files carry a hash in their name, so the browser shows the new version on
the next page load.

## 8. Monitoring

- Add an external uptime check (for example UptimeRobot or Better Stack, free tier) on
  `https://<HUB_DOMAIN>/health/live` every 5 minutes, with an alert to the owner.
- Docker restarts a crashed service (`restart: unless-stopped`) and marks the API unhealthy when the database is not
  reachable (`/health/ready`, answered only inside the server; Caddy returns 404 for it from outside).
- Logs: `docker compose -f docker-compose.prod.yml --env-file .env.production logs -f api`.

## 9. Security notes

- Only Caddy publishes ports (80, 443). The API and PostgreSQL are reachable on the internal Docker network only.
- The API trusts `X-Forwarded-For` only from the compose network `172.30.0.0/24` (`Proxy__KnownNetwork`), so the
  sign-in rate limit counts real client addresses.
- HSTS, the content security policy and the other security headers are set by the API (docs/security/asvs-l2.md).
- `.env.production` holds every secret; it is git-ignored and must stay on the server.
