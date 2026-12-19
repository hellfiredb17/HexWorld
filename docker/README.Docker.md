# Run a server with Docker

Use Docker Desktop in Linux container mode or Docker Engine with Compose v2 and BuildKit. Run commands from the repository root. Choose one server at a time on localhost TCP port 7777.

## HawkNet chat lobby

```sh
docker compose -f docker/docker-compose.yml up -d --build
docker compose -f docker/docker-compose.yml logs -f
```

Look for `HawkNet server running.` Connect a HawkNet client to 127.0.0.1 on port 7777. Ctrl+C leaves the log viewer. Stop the project with `docker compose -f docker/docker-compose.yml down`.

The server is stateless. It needs no credentials. Both profiles listen on all container interfaces and accept any source IP because Docker forwards connections. Compose publishes only to host loopback. Other containers on the same network can connect. TLS is off. Keep these examples on trusted networks.

For a standalone deployment with a read-only root filesystem, build with `./docker/build.ps1` or `bash docker/build.sh`, then run `docker compose -f docker/docker-compose.prod.yml up -d`. Use the same file with `down` to stop. The Bash wrapper `bash docker/deploy.sh` adds --wait. Check logs for application readiness.

## Managed ClanIronSim

This separate project requires an existing configured Supabase backend with the game's schema and an operator account. First create a private configuration directory from PowerShell.

```powershell
New-Item -ItemType Directory docker/operator
Copy-Item docker/config/operator.example.json docker/operator/operator.json
Copy-Item docker/config/backend.example.json docker/operator/backend.json
```

Edit backend.json with the HTTPS project origin and an sb_publishable_ key. Supply HAWKNET_OPERATOR_EMAIL and HAWKNET_OPERATOR_PASSWORD in the shell environment. Keep credentials out of source control. Docker administrators can inspect container environment variables.

```sh
docker compose -f docker/docker-compose.managed.yml build
docker compose -f docker/docker-compose.managed.yml run --rm managed list
docker compose -f docker/docker-compose.managed.yml run --rm --service-ports managed create "First game"
```

Record the game ID printed at startup. Stop with Ctrl+C. For an interrupted game, run list and replace GAME_ID below with its GUID.

```sh
docker compose -f docker/docker-compose.managed.yml run --rm --service-ports managed recover GAME_ID
```

The named games volume persists /data across runs. Preserve it for recovery. The profile advertises 127.0.0.1 to local clients. Rebuild after editing either server profile.

See [validation](TESTING_AND_VALIDATION.md) and [settings](ENVIRONMENT_VARIABLES.md).
