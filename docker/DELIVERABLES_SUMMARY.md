# Docker review status

Both Linux images built on Docker Desktop with engine 29.10.2. All three Compose files passed validation. The TCP smoke test passed.

Both HawkNet Compose deployments accepted a real client into chat_lobby on localhost port 7777. Each ran as app and logged a graceful stop with exit code 0. The production root filesystem was read-only.

The ClanIronSim image started in standalone server mode and entered match. Two separate non-root containers wrote and read the same test volume. The managed entrypoint rejected missing configuration and requested credentials with a synthetic backend configuration on an isolated network.

Authenticated list, create and recovery passed against Supabase using docker run with a separate test volume. After a forced container kill, list found the checkpoint and a new container hosted the same game ID. A graceful stop exited 0 and produced a newer checkpoint. The test containers and volume were removed. See the [setup guide](README.Docker.md) and [validation steps](TESTING_AND_VALIDATION.md).

