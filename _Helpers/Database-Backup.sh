#!/usr/bin/env bash
# SERVER: backs up the database (and media) to /var/backups/<app> and HiDrive.
# Usage: Database-Backup.sh [--local]    --local: no upload and no cleanup
# Needs database.conf next to this script and HIDRIVE_PATH in .env
set -euo pipefail
umask 077

PROJECT_DIR="$(cd "$(dirname "$0")" && pwd)"
# tr: the file may have Windows line endings
. <(tr -d '\r' < "${PROJECT_DIR}/database.conf")

APP="${NAME,,}"
DB_CONTAINER="${APP}-db"
BACKUP_DIR="/var/backups/${APP}"
TIMESTAMP=$(date +%Y%m%d_%H%M%S)
DB_FILE="${BACKUP_DIR}/${APP}_${TIMESTAMP}.sql.gz"
MEDIA_FILE="${BACKUP_DIR}/${APP}-media_${TIMESTAMP}.tar.gz"
LOCAL_ONLY="${1:-}"

# Make sure rclone finds its config even without HOME (systemd, Komodo hooks)
export RCLONE_CONFIG="${RCLONE_CONFIG:-/root/.config/rclone/rclone.conf}"

if [ "${LOCAL_ONLY}" != "--local" ]; then
    # Read the single value instead of sourcing .env, passwords may contain shell characters
    HIDRIVE_PATH=$(sed -n 's/^HIDRIVE_PATH=//p' "${PROJECT_DIR}/.env" | tr -d '\r"')
    if [ -z "${HIDRIVE_PATH}" ]; then
        echo "ERROR: HIDRIVE_PATH is missing in ${PROJECT_DIR}/.env" >&2
        exit 1
    fi
fi

# Stack not running (first deploy, manual stop): nothing to protect, do not block the deploy
if [ "$(docker inspect -f '{{.State.Running}}' "${DB_CONTAINER}" 2>/dev/null || echo false)" != "true" ]; then
    echo "WARNING: ${DB_CONTAINER} is not running, skipping backup"
    exit 0
fi

mkdir -p "${BACKUP_DIR}"

# Remove partial files if anything fails before all archives are verified
PARTIAL=true
trap 'if [ "${PARTIAL}" = "true" ]; then rm -f "${DB_FILE}" "${MEDIA_FILE}"; fi' EXIT

echo "=== Running database backup ==="
# No -t here: a TTY would alter line endings and corrupt the dump
docker exec -i "${DB_CONTAINER}" pg_dump -U "${APP}" "${APP}" | gzip > "${DB_FILE}"

gzip -t "${DB_FILE}"
if ! gzip -dc "${DB_FILE}" | tail -n 10 | grep -q "PostgreSQL database dump complete"; then
    echo "ERROR: database dump incomplete or empty" >&2
    exit 1
fi

FILES=("${DB_FILE}")

if [ "${MEDIA:-false}" = "true" ]; then
    echo "=== Running media backup ==="
    tar -czf "${MEDIA_FILE}" -C "${PROJECT_DIR}" media
    gzip -t "${MEDIA_FILE}"
    FILES+=("${MEDIA_FILE}")
fi

# Archives verified, keep them locally even if the upload fails
PARTIAL=false

if [ "${LOCAL_ONLY}" != "--local" ]; then
    echo "=== Uploading to HiDrive ==="
    for file in "${FILES[@]}"; do
        rclone copy "${file}" "${HIDRIVE_PATH}/"
    done

    echo "=== Cleaning up local backups older than 7 days ==="
    find "${BACKUP_DIR}" -name "${APP}_*.sql.gz" -mtime +7 -delete
    find "${BACKUP_DIR}" -name "${APP}-media_*.tar.gz" -mtime +7 -delete

    echo "=== Cleaning up remote backups (keep last 3) ==="
    for pattern in "${APP}_*.sql.gz" "${APP}-media_*.tar.gz"; do
        rclone lsf "${HIDRIVE_PATH}/" --files-only --include "${pattern}" \
            | sort \
            | head -n -3 \
            | while read -r file; do
                rclone deletefile "${HIDRIVE_PATH}/${file}"
            done
    done
fi

echo "=== Done: ${FILES[*]} ==="
