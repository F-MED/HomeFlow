#!/bin/sh
set -eu
: "${RESTIC_PASSWORD:?Set BACKUP_KEY before enabling backups}"
export RESTIC_REPOSITORY=/backup/repo
if [ ! -f "$RESTIC_REPOSITORY/config" ]; then restic init; fi
archive() {
    cd /scratch
    pg_dump -h db -U homeflow -Fc -f household.dump homeflow || return 1
    restic backup --host homeflow /scratch/household.dump || return 1
    rm -f household.dump
    date -u +%FT%TZ > /status/local
    restic forget --keep-daily 14 --keep-weekly 8 --prune
}
copy_drive() {
    target="rclone:${DRIVE_REMOTE}"
    restic -r "$target" cat config >/dev/null || restic -r "$target" init || return 1
    RESTIC_FROM_PASSWORD="$RESTIC_PASSWORD" restic -r "$target" copy --from-repo "$RESTIC_REPOSITORY" || return 1
    date -u +%FT%TZ > /status/drive
    restic -r "$target" forget --keep-daily 14 --keep-weekly 8 --prune
}
while :; do
    today=$(date -u +%F)
    if [ ! -s /status/local ] || [ "$(cut -c1-10 /status/local)" != "$today" ]; then
        archive || echo "Local backup failed" >&2
    fi
    if [ -n "$DRIVE_REMOTE" ] && [ -s /status/local ] && { [ ! -s /status/drive ] || [ /status/local -nt /status/drive ]; }; then
        copy_drive || echo "Drive upload failed" >&2
    fi
    sleep 1800
done
