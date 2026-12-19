#!/usr/bin/env bash
set -euo pipefail

if (( $# )); then
    echo 'Usage: VERSION=latest bash docker/build.sh' >&2
    exit 2
fi

cd "$(dirname "$0")/.."
exec docker build --file docker/Dockerfile --tag "hawknet-server:${VERSION:-latest}" .
