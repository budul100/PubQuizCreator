#!/usr/bin/env bash
set -euo pipefail
umask 077

APPNAME="pubquizcreator"
CONTAINER="${APPNAME}-db"
DB_NAME="${APPNAME}"
DB_USER="${APPNAME}"

# Bind-mounted app data next to docker-compose.yml, only the ones that exist are archived
DATA_ITEMS=(data media templates settings.override.json)

TIMESTAMP=$(date +%Y%m%d_%H%M%S)
DUMP_FILENAME="${APPNAME}_${TIMESTAMP}.sql.gz"
FILES_FILENAME="${APPNAME}_${TIMESTAMP}_files.tar.gz"

HIDRIVE_PATH="hidrive:users/budul/Backups/PubQuizCreator"
BACKUP_DIR="/var/backups/${APPNAME}"
PROJECT_DIR="/opt/${APPNAME}"
DUMP_FILE="${BACKUP_DIR}/${DUMP_FILENAME}"
FILES_FILE="${BACKUP_DIR}/${FILES_FILENAME}"

# Make sure rclone finds its config even without HOME (systemd, Komodo hooks)
export RCLONE_CONFIG="${RCLONE_CONFIG:-/root/.config/rclone/rclone.conf}"

PARTIAL=true

# On any exit: remove the partial local archives
cleanup() {
    if [ "${PARTIAL}" = "true" ]; then
        rm -f "${DUMP_FILE}" "${FILES_FILE}"
    fi
}
trap cleanup EXIT

# Database container not running (first deploy): nothing to protect, do not block the deploy
if [ "$(docker inspect -f '{{.State.Running}}' "${CONTAINER}" 2>/dev/null || echo false)" != "true" ]; then
    echo "WARNING: ${CONTAINER} is not running, skipping backup"
    PARTIAL=false
    exit 0
fi

mkdir -p "${BACKUP_DIR}"

echo "=== Running database backup ==="

# pg_dump is consistent on a live database, the container keeps running
# No -t here: a TTY would alter line endings and corrupt the dump
docker exec "${CONTAINER}" pg_dump -U "${DB_USER}" -d "${DB_NAME}" | gzip > "${DUMP_FILE}"

gzip -t "${DUMP_FILE}"
if ! zcat "${DUMP_FILE}" | tail -n 20 | grep "PostgreSQL database dump complete" > /dev/null; then
    echo "ERROR: dump is incomplete: ${DUMP_FILENAME}" >&2
    exit 1
fi

EXISTING=()
for item in "${DATA_ITEMS[@]}"; do
    if [ -e "${PROJECT_DIR}/${item}" ]; then
        EXISTING+=("${item}")
    fi
done

# Single files and uploads, the web container keeps running
if [ "${#EXISTING[@]}" -gt 0 ]; then
    echo "=== Running files backup: ${EXISTING[*]} ==="
    tar -czf "${FILES_FILE}" -C "${PROJECT_DIR}" "${EXISTING[@]}"
    gzip -t "${FILES_FILE}"
    tar -tzf "${FILES_FILE}" > /dev/null
fi

# Archives verified, keep them locally even if the upload fails
PARTIAL=false

echo "=== Uploading to HiDrive ==="
rclone copy "${DUMP_FILE}" "${HIDRIVE_PATH}/"
if [ -f "${FILES_FILE}" ]; then
    rclone copy "${FILES_FILE}" "${HIDRIVE_PATH}/"
fi

echo "=== Cleaning up local backups older than 7 days ==="
find "${BACKUP_DIR}" \( -name "${APPNAME}_*.sql.gz" -o -name "${APPNAME}_*_files.tar.gz" \) -mtime +7 -delete

echo "=== Cleaning up remote backups (keep last 3) ==="
for pattern in "${APPNAME}_*.sql.gz" "${APPNAME}_*_files.tar.gz"; do
    rclone lsf "${HIDRIVE_PATH}/" --files-only --include "${pattern}" \
        | sort \
        | head -n -3 \
        | while read -r file; do
            rclone deletefile "${HIDRIVE_PATH}/${file}"
        done
done

echo "=== Done: ${DUMP_FILENAME} ==="
