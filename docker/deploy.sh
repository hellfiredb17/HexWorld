#!/usr/bin/env bash
set -euo pipefail

cd "$(dirname "$0")"
compose=(docker compose -f docker-compose.prod.yml)
if (( $# == 1 )) && [[ "$1" == --validate-only ]]; then
    exec "${compose[@]}" config --quiet
elif (( $# )); then
    echo 'Usage: bash docker/deploy.sh [--validate-only]' >&2
    exit 2
fi

exec "${compose[@]}" up -d --wait
