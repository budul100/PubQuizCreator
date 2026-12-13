#!/usr/bin/env bash
set -euo pipefail
umask 077

APPNAME="pubquizcreator"
DB_CONTAINER="${APPNAME}-db"
DB_USER="${APPNAME}"
DB_NAME="${APPNAME}"

TIMESTAMP=$(date +%Y%m%d_%H%M%S)
DB_FILENAME="${APPNAME}_${TIMESTAMP}.sql.gz"
MEDIA_FILENAME="${APPNAME}-media_${TIMESTAMP}.tar.gz"

HIDRIVE_PATH="hidrive:users/budul/Backups/PubQuizCreator"
BACKUP_DIR="/var/backups/${APPNAME}"
PROJECT_DIR="/opt/${APPNAME}"
DB_FILE="${BACKUP_DIR}/${DB_FILENAME}"
MEDIA_FILE="${BACKUP_DIR}/${MEDIA_FILENAME}"

# Make sure rclone finds its config even without HOME (systemd, Komodo hooks)
export RCLONE_CONFIG="${RCLONE_CONFIG:-/root/.config/rclone/rclone.conf}"

# Remove partial local files if anything fails before both archives are verified
PARTIAL=true
trap 'if [ "${PARTIAL}" = "true" ]; then rm -f "${DB_FILE}" "${MEDIA_FILE}"; fi' EXIT

# Stack not running (first deploy, manual stop): nothing to protect, do not block the deploy
if [ "$(docker inspect -f '{{.State.Running}}' "${DB_CONTAINER}" 2>/dev/null || echo false)" != "true" ]; then
    echo "WARNING: ${DB_CONTAINER} is not running, skipping backup"
    PARTIAL=false
    exit 0
fi

mkdir -p "${BACKUP_DIR}"

echo "=== Running database backup ==="
# No -t here: a TTY would alter line endings and corrupt the dump
docker exec -i "${DB_CONTAINER}" pg_dump -U "${DB_USER}" "${DB_NAME}" | gzip > "${DB_FILE}"

gzip -t "${DB_FILE}"
if ! gzip -dc "${DB_FILE}" | tail -n 5 | grep -q "PostgreSQL database dump complete"; then
    echo "ERROR: database dump incomplete or empty" >&2
    exit 1
fi

echo "=== Running media backup ==="
tar -czf "${MEDIA_FILE}" -C "${PROJECT_DIR}" media
gzip -t "${MEDIA_FILE}"

# Both archives verified, keep them locally even if the upload fails
PARTIAL=false

echo "=== Uploading to HiDrive ==="
rclone copy "${DB_FILE}" "${HIDRIVE_PATH}/"
rclone copy "${MEDIA_FILE}" "${HIDRIVE_PATH}/"

echo "=== Cleaning up local backups older than 7 days ==="
find "${BACKUP_DIR}" -name "${APPNAME}_*.sql.gz" -mtime +7 -delete
find "${BACKUP_DIR}" -name "${APPNAME}-media_*.tar.gz" -mtime +7 -delete

echo "=== Cleaning up remote backups (keep last 3) ==="
for pattern in "${APPNAME}_*.sql.gz" "${APPNAME}-media_*.tar.gz"; do
    rclone lsf "${HIDRIVE_PATH}/" --files-only --include "${pattern}" \
        | sort \
        | head -n -3 \
        | while read -r file; do
            rclone deletefile "${HIDRIVE_PATH}/${file}"
        done
done

echo "=== Done: ${DB_FILENAME}, ${MEDIA_FILENAME} ==="
