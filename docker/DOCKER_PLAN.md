# Docker implementation plan

1. Publish HawkNet.CommandLine with its actual project references and a .NET 8 runtime. Use the server command and SIGINT for shutdown.
2. Configure local TCP access, non-root execution and standalone Compose deployments. Align build and smoke-test scripts.
3. Preserve managed hosting through ClanIronSim.CommandLine with separate operator files and persistent storage.
4. Run [acceptance checks](TESTING_AND_VALIDATION.md) on a Docker host. Managed integration requires a configured backend.

See the [review status](DELIVERABLES_SUMMARY.md).
