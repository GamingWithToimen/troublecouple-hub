#!/usr/bin/env bash
# Restore test (Phase 11): restores the newest dump into a throwaway PostgreSQL inside this container and compares
# the row count of every table with the live database. Prints PASS or FAIL; the live database is only read.
#   ./dev.ps1 restore-test   or   make restore-test
set -euo pipefail
dump=$(ls -1t /backups/daily/hub-*.dump 2>/dev/null | head -1 || true)
[ -n "$dump" ] || { echo "FAIL: no backup in /backups/daily" >&2; exit 1; }

scratch=$(mktemp -d); chown postgres "$scratch"
# The scratch server must not see the PG* variables that point at the live database.
scratch_run() { env -u PGHOST -u PGUSER -u PGPASSWORD -u PGDATABASE gosu postgres "$@"; }
scratch_run initdb -D "$scratch/data" -A trust >/dev/null
scratch_run pg_ctl -D "$scratch/data" -o "-p 5499 -k $scratch" -w start >/dev/null
trap 'scratch_run pg_ctl -D "$scratch/data" -m immediate stop >/dev/null; rm -rf "$scratch"' EXIT
scratch_run createdb -h "$scratch" -p 5499 -U postgres restored
scratch_run pg_restore --no-owner -h "$scratch" -p 5499 -U postgres -d restored "$dump"

counts() { # "table count" per table in public, for the database the PG* variables point at
  psql -At -c "select table_name from information_schema.tables where table_schema='public' and table_type='BASE TABLE' order by 1" |
    while read -r t; do echo "$t $(psql -At -c "select count(*) from \"$t\"")"; done
}

live=$(counts)
restored=$(PGHOST="$scratch" PGPORT=5499 PGUSER=postgres PGDATABASE=restored PGPASSWORD= counts)
# The live database may have gained rows since the backup ran; a restore test right after a backup should match.
if [ "$live" = "$restored" ]; then
  echo "PASS: $(echo "$restored" | wc -l) tables restored from ${dump##*/} with the same row counts"
else
  echo "FAIL: row counts differ between the live database and ${dump##*/}" >&2
  diff <(echo "$live") <(echo "$restored") >&2 || true
  exit 1
fi
