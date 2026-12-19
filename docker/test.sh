#!/usr/bin/env bash
set -euo pipefail

if (( $# )); then
    echo 'Usage: VERSION=latest bash docker/test.sh' >&2
    exit 2
fi

cd "$(dirname "$0")"
docker compose -f docker-compose.yml config --quiet
docker compose -f docker-compose.prod.yml config --quiet

# Docker allocates a free port. Only remove this test's container.
container=$(docker run --pull never -d -p 127.0.0.1::7777 "hawknet-server:${VERSION:-latest}")
trap 'docker rm -f "$container" >/dev/null' EXIT
endpoint=$(docker port "$container" 7777/tcp)
port=${endpoint##*:}

for ((attempt=1; attempt<=30; attempt++)); do
    if [[ $(docker inspect -f '{{.State.Running}}' "$container") != true ]]; then
        break
    fi
    if [[ $(docker logs "$container" 2>&1) == *"HawkNet server running."* ]] &&
        (echo -n >"/dev/tcp/127.0.0.1/$port") 2>/dev/null; then
        echo "HawkNet accepted a TCP connection on $endpoint"
        exit 0
    fi
    sleep 1
done

docker logs "$container" >&2
echo 'HawkNet failed to start or accept TCP connections.' >&2
exit 1
