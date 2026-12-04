#!/usr/bin/env bash
# Restore (Phase 11, docs/deploy.md). Runs in the "ops" container while the api service is stopped:
#   ./dev.ps1 restore 2026-12-04   or   make restore DATE=2026-12-04
# Replaces the database with /backups/daily/hub-<date>.dump (or weekly) and the media volume with media-<date>.tgz.
set -euo pipefail
day="${1:?usage: restore.sh YYYY-MM-DD}"
dump=$(ls /backups/daily/hub-"$day".dump /backups/weekly/hub-"$day".dump 2>/dev/null | head -1 || true)
[ -n "$dump" ] || { echo "no backup for $day in /backups/daily or /backups/weekly" >&2; exit 1; }
media="${dump%/*}/media-$day.tgz"

echo "restoring database from $dump"
pg_restore --clean --if-exists --no-owner -d "$PGDATABASE" "$dump"
if [ -f "$media" ]; then
  echo "restoring media from $media"
  find /data/media -mindepth 1 -delete
  tar xzf "$media" -C /data/media
fi
echo "restore of $day done"
