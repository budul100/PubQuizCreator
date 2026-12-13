#!/bin/sh
# Runs inside the database container, used by the server and the local restore script.
# Usage: db-restore.sh <dump.sql|dump.sql.gz> <app name = database = user>
set -eu

file=$1
app=$2

case "$file" in
    *.gz) gzip -t "$file"; read_dump="gzip -dc" ;;
    *)    read_dump="cat" ;;
esac

# Check everything before the database is dropped
if ! $read_dump "$file" | tail -n 10 | grep -q "PostgreSQL database dump complete"; then
    echo "ERROR: dump is incomplete (end marker missing)" >&2
    exit 1
fi

for extension in $($read_dump "$file" | sed -nE 's/^CREATE EXTENSION IF NOT EXISTS "?([A-Za-z0-9_-]+)"?.*/\1/p'); do
    found=$(psql -X -U "$app" -d postgres -tAc "SELECT count(*) FROM pg_available_extensions WHERE name = '$extension'")
    if [ "$found" = "0" ]; then
        echo "ERROR: extension '$extension' is not available on this server" >&2
        exit 1
    fi
done

psql -X -q -v ON_ERROR_STOP=1 -U "$app" -d postgres -c "DROP DATABASE IF EXISTS $app WITH (FORCE)"
psql -X -q -v ON_ERROR_STOP=1 -U "$app" -d postgres -c "CREATE DATABASE $app"

# Owners and grants are removed: everything belongs to the app user, whatever the dump says
$read_dump "$file" \
    | sed -E '/^(ALTER .+ OWNER TO [^;]+;|GRANT .+ TO [^;]+;|REVOKE .+ FROM [^;]+;|ALTER DEFAULT PRIVILEGES .+;)$/d' \
    | psql -X -q -v ON_ERROR_STOP=1 -U "$app" -d "$app" > /dev/null

echo "    $(psql -X -U "$app" -d "$app" -tAc "SELECT count(*) FROM information_schema.tables WHERE table_schema = 'public'") tables restored"
