#!/usr/bin/env bash
# Komodo pre_deploy hook: a non-zero exit code aborts the deploy
set -euo pipefail

cd "$(dirname "$0")"
./export.sh
