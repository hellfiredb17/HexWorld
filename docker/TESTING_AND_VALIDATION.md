# Docker acceptance checks

From the repository root with a local Docker daemon and Bash, run

```sh
bash docker/build.sh
bash docker/test.sh
docker compose -f docker/docker-compose.managed.yml config --quiet
docker compose -f docker/docker-compose.managed.yml build
```

The smoke test validates both generic Compose files, starts the generic image on a dynamically assigned loopback port, checks the startup message and TCP connection, then removes the test container. It does not perform a game handshake.

Follow the [setup guide](README.Docker.md) for each deployment. Verify a real client can join. For generic Compose, run stop and inspect logs for "HawkNet server stopped." before down. For managed testing use a disposable backend account and verify list, create and recovery from an interrupted checkpoint across containers.

For a client handshake from the repository root with the .NET SDK, run this while either generic deployment is up. Expect a player ID and chat_lobby, then type quit.

```sh
dotnet run --project HawkNet.CommandLine -- client --config HawkNet.CommandLine/Config/game-client.json --host 127.0.0.1 --port 7777
```
