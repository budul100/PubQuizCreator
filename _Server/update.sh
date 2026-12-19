#!/usr/bin/env bash
# Manual and workflow update: backup first, then pull and restart
set -eu

cd "$(dirname "$0")"

echo "=== Backing up data ==="
./pre-deploy.sh

echo "=== Pulling latest images ==="
docker compose pull --quiet

echo "=== Starting / updating containers ==="
docker compose up -d --no-build --remove-orphans

echo "=== Removing old dangling images ==="
docker image prune -f

echo "=== Update finished successfully ==="
