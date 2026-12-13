#!/usr/bin/env bash
# SERVER: restores a backup into the running stack.
# Usage: Database-Restore.sh [dump.sql.gz] [media.tar.gz]    without arguments it asks
set -euo pipefail

PROJECT_DIR="$(cd "$(dirname "$0")" && pwd)"
. <(tr -d '\r' < "${PROJECT_DIR}/database.conf")

APP="${NAME,,}"
DB_CONTAINER="${APP}-db"
WEB_CONTAINER="${APP}-web"
BACKUP_DIR="/var/backups/${APP}"

DB_FILE=""
MEDIA_FILE=""
FILES=("$@")

if [ ${#FILES[@]} -eq 0 ]; then
    echo "Backups in ${BACKUP_DIR}:"
    ls -1 "${BACKUP_DIR}" 2>/dev/null || true
    read -rp "Database backup (file name or path): " entered
    [ -f "${entered}" ] || entered="${BACKUP_DIR}/${entered}"
    FILES=("${entered}")
fi

for file in "${FILES[@]}"; do
    [ -f "${file}" ] || { echo "ERROR: file not found: ${file}" >&2; exit 1; }
    case "${file}" in
        *.tar.gz)       MEDIA_FILE="${file}" ;;
        *.sql.gz|*.sql) DB_FILE="${file}" ;;
        *)              echo "ERROR: unknown file type: ${file}" >&2; exit 1 ;;
    esac
done

[ -n "${DB_FILE}" ] || { echo "ERROR: no database backup given" >&2; exit 1; }

# The media archive carries the same timestamp as the database backup
if [ -z "${MEDIA_FILE}" ] && [ "${MEDIA:-false}" = "true" ]; then
    candidate="${DB_FILE/${APP}_/${APP}-media_}"
    candidate="${candidate%.sql.gz}.tar.gz"
    if [ -f "${candidate}" ]; then
        read -rp "Also restore media from $(basename "${candidate}")? (Y/n) " answer
        [ "${answer,,}" = "n" ] || MEDIA_FILE="${candidate}"
    fi
fi

if [ "$(docker inspect -f '{{.State.Running}}' "${DB_CONTAINER}" 2>/dev/null || echo false)" != "true" ]; then
    echo "ERROR: ${DB_CONTAINER} is not running" >&2
    exit 1
fi

echo
echo "Database backup: ${DB_FILE}"
[ -z "${MEDIA_FILE}" ] || echo "Media backup:    ${MEDIA_FILE}"
echo "The database '${APP}' on this SERVER will be replaced."
read -rp "Type '${APP}' to continue: " answer
[ "${answer}" = "${APP}" ] || { echo "Aborted."; exit 1; }

echo "=== Saving the current state (local only) ==="
"${PROJECT_DIR}/Database-Backup.sh" --local

extension=".sql"
[[ "${DB_FILE}" != *.gz ]] || extension=".sql.gz"

docker stop "${WEB_CONTAINER}" > /dev/null
# The web container stays stopped on errors, otherwise the app would start on a half restored database
trap 'echo "ERROR: restore failed, ${WEB_CONTAINER} is still stopped" >&2' ERR

echo "=== Restoring database ==="
docker cp "${PROJECT_DIR}/db-restore.sh" "${DB_CONTAINER}:/tmp/db-restore.sh"
docker cp "${DB_FILE}" "${DB_CONTAINER}:/tmp/restore${extension}"
docker exec "${DB_CONTAINER}" sh /tmp/db-restore.sh "/tmp/restore${extension}" "${APP}"
docker exec "${DB_CONTAINER}" rm -f "/tmp/restore${extension}" /tmp/db-restore.sh

if [ -n "${MEDIA_FILE}" ]; then
    echo "=== Restoring media ==="
    owner=$(stat -c '%u:%g' "${PROJECT_DIR}/media" 2>/dev/null || true)
    # Existing files stay, files with the same name are overwritten
    tar -xzf "${MEDIA_FILE}" -C "${PROJECT_DIR}"
    [ -z "${owner}" ] || chown -R "${owner}" "${PROJECT_DIR}/media"
    chmod -R u+rwX,go+rX "${PROJECT_DIR}/media"
fi

docker start "${WEB_CONTAINER}" > /dev/null
echo "=== Done: $(basename "${DB_FILE}") ==="
