#!/usr/bin/env bash
# Nightly backup (Phase 11, docs/deploy.md). Runs in a postgres:17 container with the media volume mounted.
#   backup.sh loop   wait for 03:30 (TZ), back up, repeat   (the "backup" service)
#   backup.sh once   back up now                             (./dev.ps1 backup, make backup)
# Writes /backups/daily/hub-YYYY-MM-DD.dump (pg_dump -Fc) and media-YYYY-MM-DD.tgz; on Sundays also copies both to
# /backups/weekly. Keeps the newest 14 daily and 8 weekly of each.
set -euo pipefail

keep() { # keep <dir> <pattern> <count>: delete all but the newest <count> matches (none is fine)
  local files; files=$(find "$1" -maxdepth 1 -name "$2" -printf '%T@ %p
' | sort -rn | cut -d' ' -f2-)
  [ -z "$files" ] || echo "$files" | tail -n +"$(($3 + 1))" | xargs -r rm -f
}

backup_once() {
  local day; day=$(date +%F)
  mkdir -p /backups/daily /backups/weekly
  pg_dump -Fc --no-owner -f "/backups/daily/hub-$day.dump.partial"
  mv "/backups/daily/hub-$day.dump.partial" "/backups/daily/hub-$day.dump"
  tar czf "/backups/daily/media-$day.tgz.partial" -C /data/media .
  mv "/backups/daily/media-$day.tgz.partial" "/backups/daily/media-$day.tgz"
  if [ "$(date +%u)" = 7 ]; then
    cp "/backups/daily/hub-$day.dump" "/backups/daily/media-$day.tgz" /backups/weekly/
  fi
  keep /backups/daily 'hub-*.dump' 14; keep /backups/daily 'media-*.tgz' 14
  keep /backups/weekly 'hub-*.dump' 8; keep /backups/weekly 'media-*.tgz' 8
  echo "backup $day done: $(du -h "/backups/daily/hub-$day.dump" | cut -f1) database, $(du -h "/backups/daily/media-$day.tgz" | cut -f1) media"
}

case "${1:-once}" in
  once) backup_once ;;
  loop)
    while true; do
      now=$(date +%s); next=$(date -d "today 03:30" +%s)
      [ "$next" -le "$now" ] && next=$(date -d "tomorrow 03:30" +%s)
      echo "next backup at $(date -d "@$next")"
      sleep $((next - now))
      backup_once || echo "backup FAILED at $(date)" >&2
    done ;;
  *) echo "usage: backup.sh once|loop" >&2; exit 2 ;;
esac
