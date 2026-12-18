# HawkNet desktop game management

Desktop owns multiple independent games. Players discover and join through the client. Keep shared navigation and game contracts free of Avalonia so Unity can supply a host. Docker deployment is future work. Closing or killing Desktop stops all of its games.

## Execution and review

Assign one fresh agent per task. Read this file and AGENTS.md before editing. Coordinate interfaces with the lead, preserve existing work and avoid unrelated changes. Report files, tests, limitations and design blockers. Each handoff requires review and correction before acceptance. Run focused regression tests plus the full HawkNet.Tests suite and check published Desktop configuration. Keep live service changes separate from local tests.

## 1. Navigation foundation

Rename Desktop/Config/operator-ui.json to desktop-ui.json and update build, publish and startup references. Add optional nonnegative minimumDisplayMilliseconds to every ViewStagehand page and modal. Start timing when shown. Run handlers immediately, delay only outgoing navigation, support cancellation, superseded requests, pop and shutdown. Verify omitted and zero preserve behavior. Introduce standalone Loading at startup, check backend readiness concurrently and route to sign-in or setup through JSON. Preserve authentication, setup and reset.

## 2. Directory actions and creation UI

After 1, connect Create Game, Cancel, Submit and Refresh through desktop-ui.json and ViewStagehand. Use the management contract from 3. Desktop forwards named actions and renders results. On registration success return to the automatically refreshed main page. On failure show a retryable error. Repeated refresh must show a single row per game. Test both paths and remove direct CreateInstanceRequested wiring.

## 3. Independent hosted games

Provide a HawkNet management interface and desktop implementation using a separate launcher, match runtime, config, endpoint and publisher per game. Start a match and load its world without showing lobby or match screens. Await registration. Track stable instance identity and roll back failed launches. Verify two games coexist and a failed launch leaves existing games running. Coordinate contracts with 2, 5, 6 and 7.

## 4. Client discovery

Expose joinable games across owners through a limited backend read contract and connect client discovery and join. Preserve owner-only management and existing connection paths. Exclude expired, closed and full games from joinable listings. Test separate accounts and connection details. Supply migrations locally without deploying.

## 5. End Game

After 2 and 3, route End Game through JSON. Check ownership and selected instance identity, stop and unregister only that host, record permanent ending and refresh. Verify another owner cannot stop it, cleanup errors are visible and the other game remains joinable. Natural completion is also permanent.

## 6. Snapshots and shutdown

Save an initial complete snapshot before publication, periodically every 60 seconds by default (configurable per game) and on orderly shutdown. Capture consistent world and simulation progress, settings and owner identity. Use versioned, isolated storage and preserve the last valid save across interrupted writes. Persist permanent endings. Shut down all hosts on exit and unregister gracefully. Test independent intervals, failures, clean exit and stale heartbeat expiry after process death.

## 7. Manual recovery

After 5 and 6, list interrupted games privately for their owner on the main page, including last snapshot time. Route Recover through JSON. Restore only the selected game from the latest valid state and republish once ready. Handle stale registrations, failed restores and retries. Verify two interrupted games, one restored, and exclusion of natural and explicit endings.

## 8. Retire desktop legacy navigation

After integration remove desktop-flow.json, its copy rule and desktop manager dependency on legacy transitions. Keep shared CoreUx consumers working. Limit Program.cs to bootstrap. Move desktop composition, window lifetime and tool factories into the desktop host. Preserve tool shortcuts and client startup. Consolidate the redundant client factory overload and migrate tests calling the old factory. Check clean publish, account routes, management and client entry points.

## 9. Local management during directory outages

Use the HawkNet management interface to list running hosts for the signed-in owner independently of backend availability. Merge publication status by instance ID. Keep recovery and End Game usable when a directory request fails or a listing expires. Distinguish games hosted elsewhere and pending cleanup. Preserve owner checks and the existing registration requirement for new games.

Verify two local games survive a failed refresh. End one offline, confirm the other is reachable, retry remote cleanup and refresh after reconnection without duplicates. Test stale listings and owner isolation.

**Review accepted.** All 591 tests passed and the Release publish included the expected directory actions. Tests used real local host listeners and simulated directory failures. After an outage, use Refresh to check publication and Retry cleanup for stopped games. Creating or restoring a game still requires registration. An expired sign-in requires authentication again.

## 10. Complete JSON navigation

Route remaining tool, client and directory-entry actions through desktop-ui.json and ViewStagehand. Keep host-specific rendering behind interfaces. Verify route changes through a test map, including return paths, sign-in and tool shortcuts.

## 11. Per-game configuration

Expose world selection, player capacity and game settings alongside name and snapshot interval. Validate before launch and persist settings for recovery. Launch two games with different settings and verify isolation and restoration.

## 12. Remote connectivity

Support explicit bind and advertised addresses and allowed clients. Preserve local defaults. Verify discovery, joining a running match and removal from a second machine. Check unreachable addresses and restricted clients.

## 13. Snapshot management and player recovery

Show last successful save, failures and unreadable snapshots. Support manual saves, owner-confirmed discard and a defined retention policy. Verify returning player identity before restoring character control. Test corrupt saves, interrupted writes, unauthorized claims and recovery across a restart.

## 14. Game monitoring

Show per-game health, player counts, runtime and publication state. Refresh automatically without overlapping requests or losing selection. Test cancellation, offline operation, reconnect and changing player counts.

**Review accepted.** The visible directory refreshes every 10 seconds through ViewStagehand. Local games report lifecycle, uptime and connected players. Remote games show directory data. Manual actions cancel pending polls. The headless suite verified stable rows, player counts, cancellation and offline recovery. Debug and Release each passed 602 tests. The Release package contained the RefreshDirectory mapping.

## 15. Portability and Docker readiness

Separate reusable hosting and persistence logic from desktop adapters. Exercise the same lifecycle through a headless host with independent storage, configuration and networking. Verify shutdown and recovery with persistent storage, document remaining Unity and container dependencies and keep deployment separate.

### Milestone 15 implementation and verification

Desktop and the headless CLI share `ClanIronSim.HawkNet.Hosting.GameManagement` through `IGameManagement`. Desktop keeps multiple games on dynamically allocated ports. Each managed CLI process hosts one game and reads the current network profile on creation and recovery.

Publish with `dotnet publish ClanIronSim.CommandLine -c Release`. From the publish directory, supply a configured operator file and its backend configuration. Inject `HAWKNET_OPERATOR_EMAIL` and `HAWKNET_OPERATOR_PASSWORD` as secrets. Use the same operator and persistent storage across runs.

```text
dotnet ClanIronSim.CommandLine.dll managed operator.json Config/game-server.json /data create "Island"
dotnet ClanIronSim.CommandLine.dll managed operator.json Config/game-server.json /data list
dotnet ClanIronSim.CommandLine.dll managed operator.json Config/game-server.json /data recover <instance-guid>
```

Ctrl+C or Unix SIGTERM requests shutdown. Allow time for a final snapshot and directory cleanup. Use list to find interrupted games and recover one manually. A forced exit can lose changes since the last successful snapshot.

- Containers need the .NET 8 runtime, published world data, backend access and a writable persistent volume supporting file locks and atomic replacement. The sample profile is loopback-only. Configure the bind address, advertised address, allowed IPs and published port for the selected TCP or UDP transport. Deployment remains separate.
- Unity can target the .NET Standard 2.1 simulation. The hosting integration and CLI require .NET 8. Running the host in Unity would require compatible runtime, session, storage and network adapters plus a Unity view host. An independent .NET 8 host can stay external.
- Review verified an earlier Desktop save across process restarts with a simulated backend, a port conflict, a changed port and a real TCP client. Automated tests cover UDP conflicts and retry. Debug and Release each passed 603 tests. The Release solution build and both publishes succeeded. Unity, container signal handling and live Supabase authentication remain unverified.

## Wave 1 review for milestones 10 and 12

Reviewed the JSON routes, view host, server configuration and both publication paths. All 598 tests passed. A headless test changed navigation using a replacement map. A real client joined through the local LAN interface, and tests verified IP restrictions and removal after termination. The default profile remains loopback-only. Cross-machine connectivity, native dialogs and live window switching still need verification.

## Wave 2 review for milestones 11 and 13

Milestone 11 passed review. Games retain independent worlds, capacities and snapshot intervals on recovery. Clients need an installed world with the matching ID. Milestone 13 supports manual saves, status and error reporting, latest and previous snapshots, and confirmed discard with retryable cleanup. The combined suite passed all 600 tests and Release publishing succeeded.

**Milestone 13 accepted locally.** Players select a game through Find Games and sign in with their Supabase account. The host redeems a single-use, game-specific ticket. Snapshots retain the verified account-to-player mapping. Returning players sign in again after recovery, including from a fresh client. Earlier snapshots have no verified ownership for existing characters, so those slots remain reserved.

Apply `supabase/migrations/202612160001_game_ticket_lifetime.sql` after the ticket migration. In the Supabase Table Editor, change the single row in `game_ticket_settings` by setting `lifetime_seconds` to a positive whole number. The default is 45 seconds. This changes the expiration of newly issued connection tickets only. Existing tickets, active sessions and character ownership retain their original behavior.

Apply `supabase/migrations/202612150001_game_tickets.sql` after the directory migrations before using authenticated joins. Debug and Release each passed all 602 tests. Release publishing succeeded. Tests used a real TCP host restart with a simulated issuer, scripted Supabase HTTP responses, and isolated PostgreSQL checks for redemption, expiry, replay and game replacement. Live Supabase sign-in and cross-machine recovery remain unverified.

## 16. Player capacity and authenticated rejoining

**Correction — shared player session.** Define a reusable HawkNet player session interface independent of Desktop and Avalonia. Keep one authenticated player session and its backend alive across discovery, selection, joining and repeat ticket requests. Reuse an existing player sign-in, refresh automatically, and prompt only on initial authentication, sign-out or rejected renewal. Clear passwords promptly. Keep anonymous discovery, direct connections, separate host credentials and single-use tickets. Expose sign-out and dispose resources when the client closes. Test sign-in counts, refresh, sign-out, invalidation and cancellation.

Distinguish connected players and reserved sessions. Allow the verified owner of a disconnected session to discover and rejoin a full game without opening its slot to strangers. Preserve capacity and character identity across disconnects and recovery. Keep account identity private. Test a one-slot game, a second account, expiry and reconnect. Include upgrade SQL and client UI if needed. Do not deploy.

**Correction accepted.** The client owns one in-memory `IPlayerSession` for its window lifetime. Sign in once to include reserved games, then select a game and choose Join. Signing out clears the player details, results and selection. Closing the client ends the local session. Operator credentials remain separate. No additional migration is required.

The corrected suite passed all 610 tests in Debug and Release. The Release solution build and Desktop publish succeeded. An independent check using scripted HTTP responses and a simulated launcher verified one password grant, an HTTP 401 followed by automatic refresh, two distinct tickets, rejected renewal, switching accounts and sign-out. Live Supabase remains unverified.

## 17. Authentication expiration and session recovery

Propagate rejected refresh credentials distinctly from outages. Route expired Desktop management operations including creation and discard through ViewStagehand to sign-in. Preserve running games and resume registration with the same owner. Give managed CLI hosts a bounded retry cadence for reauthentication and re-publication. Verify failures, recovery, cancellation and owner isolation.

## 18. Publication health and configurable heartbeat settings

Expose publication health through the shared management interface and render it in Desktop. Distinguish delayed or failed heartbeats, authentication required and pending cleanup even if a stale row is visible. Make heartbeat interval, directory expiry and monitoring refresh configurable with safe defaults of 30, 90 and 10 seconds. Preserve ticket lifetime independence. Test status transitions, recovery, invalid settings and SQL consistency. Do not deploy.

## 19. End Game confirmation and destructive action safeguards

Use ViewStagehand and desktop-ui.json to show the selected local game's name and explain that ending it disconnects players permanently and prevents recovery. Cancel returns to the directory without changes. Confirm ends only the original instance after ownership and availability checks, then refreshes the directory. Prevent duplicate submission, handle expired sessions and stale games, and keep cleanup retries separate from confirmation. Verify with headless UI tests, including two games, cancellation and failure.

**Review accepted.** The confirmation shows the game name and endpoint. Headless checks covered two same-name games, cancellation, stale selection, double submission, failed cleanup, cleanup retry, expired authentication and refresh failure after a successful stop. All 611 tests passed in both Debug and Release. The Release solution build and Desktop publish succeeded. The published map routes End Game to confirmation and keeps cleanup separate.

## 20. Automated end-to-end integration testing

Exercise sign-in, creation, discovery, authenticated joining, saving, process interruption, manual recovery, player reclamation and confirmed ending as a repeatable scenario. Use isolated storage, local transports and a controlled backend. Assert instance and player identity, directory visibility, cleanup and isolation of a second game. Document the command and any live-service checks kept separate.

Run the scenario from the repository root with the .NET SDK and restored dependencies.

```powershell
dotnet test HawkNet.Tests --no-restore -p:UsedAvaloniaProducts= --filter FullyQualifiedName~GameLifecycleIntegrationTests
```

The test assembly has a child-process entry point for this scenario. The child signs in, creates two games, joins with a real TCP client, saves and exits without host shutdown. The parent restores the simulated directory registrations and manually recovers both games from temporary storage. A newcomer joins first so a fresh allocation cannot masquerade as the returning player's original ID. The headless Desktop UI confirms End Game. The test verifies both affected clients disconnect, the second game remains connected and only that game is recoverable after orderly shutdown.

The HTTP handler simulates Supabase responses. Run live authentication, database policy, heartbeat expiry and cross-machine checks separately. No live credentials are required for this test.

**Review accepted.** The scenario passed seven consecutive focused runs after the headless teardown fix. Debug and Release each passed all 612 tests with no skips. The Release solution build passed without warnings or errors.

## 21. Snapshot compatibility and version upgrade testing

Add representative historical snapshot fixtures and verify supported versions restore world state, game settings and verified ownership. Exercise upgrade, previous-save fallback, corrupt data and unsupported future versions. Preserve source saves on failed recovery, prevent unsupported identity claims, and document the supported version range and upgrade procedure.

**Review accepted.** All 10 compatibility cases passed. Debug and Release each passed all 622 tests with no skips. The Release solution built cleanly and both hosts published. An independent check with a copy of an earlier crash save verified byte-for-byte preservation after registration refusal, fallback for an invalid phase, TCP joining and a new checkpoint.

### Supported snapshots and upgrade procedure

Desktop and the managed CLI read and write version 1. Historical saves without account mappings and saves with verified account mappings share this format. The host reserves existing player IDs. Only a verified account with a saved mapping can reclaim its prior character. A player joining a pre-account game receives a new ID.

1. Stop the host and back up the entire game directory, including both snapshot files and lifecycle markers. Desktop uses `%LOCALAPPDATA%\HawkNet\Games`. The managed CLI uses the supplied storage directory.
2. Start the updated host with the original owner account and storage location. Select Recover, or use the managed CLI recover command with the instance ID. No JSON edits or database migrations are needed for this upgrade.
3. Check the game ID, world, settings and last save. Successful recovery writes a current version 1 checkpoint after registration. If the latest checkpoint is corrupt and the previous one is readable, recovery reports the fallback and retains the working previous file. Changes after that checkpoint may be lost.
4. If either snapshot declares a newer version, keep both files and upgrade to a host supporting that version. Recovery is blocked to avoid overwriting it. If registration fails, correct the connection or account issue and retry. Avoid Discard unless permanent removal is intended.

Run the focused compatibility checks with `dotnet test HawkNet.Tests --no-restore -p:UsedAvaloniaProducts= --filter FullyQualifiedName~SnapshotCompatibility`. The fixtures under `HawkNet.Tests/Fixtures/Snapshots` are sanitized saves from an earlier Desktop crash test and the authenticated lifecycle test.

## Multiplayer work after milestone 21

Use the existing island world for client development and testing. Defer additional worlds and world editor work. Before milestone 22 the two-client reproduction connected both players but created only one character. Tasks 24, 25 and 27 remain planned. Keep 26 on the backlog.

## 22. Character creation and spawn queue

In the simulation, reuse an authenticated returning player's existing character and navigator within the concurrent player limit. For a new character, try all designated spawn tiles first. If they are occupied, try the nearest open tile within a configurable radius of three tiles by default. Use the map's neighbor and blocking rules to exclude missing, impassable and occupied tiles. Resolve competing requests on the simulation update loop so two characters cannot take the same tile.

When neither choice is available, queue the player. Show a waiting state through the shared client interface and ViewStagehand. Retry when a valid tile opens. Remove disconnected or cancelled requests and prevent duplicate entries on reconnect. Admit a player to gameplay only after verifying that the correct character, profile and navigator are assigned. Report initialization errors explicitly. Spectators are outside this milestone.

Test a free spawn, an occupied spawn with a nearby opening, no available tile, release of one tile to competing players, cancellation, reconnect and a returning character. Use the existing island with temporary test occupancy. Process the queue first-in, first-out and display the one-based position. A waiting player uses one connection and holds one game slot.

## 23. Expose four distinct capacity measures

Expose these values through shared contracts and display them in Desktop monitoring. Show players relevant availability and queue status without exposing other accounts.

| Authority | Measure |
| --- | --- |
| HawkNet server | Current connections and maximum connections |
| Game | Active players and maximum concurrent players, with reserved slots and waiting players shown separately |
| BaaS | Unique registered players per game, retained across disconnect and recovery |
| Game map | Total and open designated spawn locations, with nearby fallback availability reported separately |

Count a unique account at its first verified, accepted join, including while waiting to spawn. An issued ticket alone does not count. Publish a migration and ownership checks for persistent registrations. Test that reconnecting does not count twice, an occupied tile never counts as open, a reserved slot is protected and connection and player limits remain independent.

### Testing and rollout for milestones 22 and 23

**Review accepted.** Debug and Release each passed all 630 tests with no skips. The solution built cleanly. Both published profiles use radius 3 and Desktop includes the admission map. Independent TCP tests verified two navigators at radius 3 and one waiting player at radius 0. Isolated PostgreSQL checks verified account proof, operator isolation, duplicate suppression and persistence across directory replacement. Live deployment and manual visual testing remain outstanding.

Apply `supabase/migrations/202612180001_game_registrations.sql` after the directory expiry migration. A redeemed ticket supplies account proof. The host confirms accepted accounts, including queued players. The database counts each account once per owner and game, across reconnects and recovery. Historical players without a prior proof enter the count on their next verified join. If the roster cannot be read, Desktop shows an unknown count.

Update both client and host together. Set `ModuleOptions.clan_iron.SpawnSearchRadius` in the host's `Config/game-server.json` before creating a game. Use 3 for normal play. Use 0 to restrict placement to designated tiles. The client uses `Config/client-admission.json` for the waiting screen and cancel and ready transitions.

Create a new two-player island and connect two accounts. At radius 3 each should receive a distinct character. At radius 0 the second should see position 1 until the first character moves off the spawn tile. Check that the host reports two connections, one active, one waiting and two registered. A third player cannot take either slot. Disconnected session reservations are displayed separately from waiting players.

## 24. Event-driven directory occupancy updates

**Planned.** Publish changes on admission, disconnection, reservation expiry, rejoin and queue changes. Keep the configurable heartbeat for liveness and retries. Serialize updates per game, combine bursts and prevent delayed updates from recreating an ended game. Test a one-slot game with two accounts, reservation visibility, outages and recovery without waiting for the next heartbeat during normal operation.

## 25. Host networking during recovery

**Planned.** Restore simulation state, player ownership and game settings from the save. Apply the current host profile for binding, advertised address, transport and allowed clients. Preserve Desktop's independent per-game port allocation and the managed CLI's configured port. Verify loopback-to-LAN and LAN-to-loopback changes, unavailable ports, refreshed discovery and preservation of both saves after failed recovery.

## 26. Ended game storage retention and cleanup

**TODO — design only.** Inventory snapshots, runtime data, temporary files, failed launches and logs. Propose retention periods, a cleanup preview and a policy for permanent end markers and unfinished backend cleanup. Protect active games, interrupted saves, unreadable or newer formats and games owned by another account. Test cleanup with isolated storage, active file leases and interrupted deletion. Agree on retention and deletion rules before enabling any automatic removal.

## 27. Single-world multiplayer client and recovery tests

**Planned.** Extend GameLifecycleIntegrationTests using the existing island. Verify each admitted player has a distinct profile, assigned navigator and valid spawn position. Verify a queued player cannot play until admitted. Capture each player's account, character and navigator before interruption. Recover, change the join order and assert every player regains the correct character and saved state. Verify no duplicate characters, no cross-account claims and continued isolation of the second game. Include a manual two-client check for waiting, admission, movement and recovery. No additional world assets or editor work.

## Review and rollout for milestones 16–18

All three tasks passed review. Apply `supabase/migrations/202612170001_game_capacity.sql` followed by `supabase/migrations/202612170002_directory_expiry.sql` after the earlier migrations and before starting updated hosts. These migrations have only been tested locally.

- Use the authenticated player session to find reserved games and request a fresh ticket for each join. The host preserves identity separately from the temporary slot reservation. Public availability updates on the next successful capacity heartbeat after session expiry.
- Desktop returns to sign-in when refresh credentials are rejected. Use the original hosting account to resume. Managed CLI retries failed replacement sign-ins every 30 seconds. Games keep running locally during authentication loss.
- In game-server.json, Server.DirectoryHeartbeatSeconds defaults to 30 (1–60) and Desktop Server.DirectoryRefreshSeconds defaults to 10 (1–86400). In Supabase, game_directory_settings.expiry_seconds defaults to 90 (90–604800). These ranges keep heartbeat intervals below expiry without another backend request. Ticket lifetime is independent.
- One failed heartbeat reports delayed publication. Further failures report failed publication. Successful updates clear the warning. Authentication and pending cleanup have separate statuses.

Debug and Release each passed all 609 tests. A real client stayed connected across simulated session replacement and republication of a missing directory row. Isolated PostgreSQL checks covered account visibility, capacity, expiry changes, ticket issue and redemption, and stale replacement. The Release solution build and both publishes succeeded. Live Supabase and cross-machine play remain unverified.

## Integration review for milestones 1–8

All eight tasks were implemented and reviewed locally. The baseline passed 573 tests. The integrated Debug and Release suites each passed 591 tests. A fresh Release publish included desktop-ui.json and the sample world, and omitted both retired Desktop maps.

- Tasks 1, 2 and 8 passed navigation, account, directory and client startup checks. Loading defaults to 500 ms in the desktop map. While hosting, sign-out and switching to client mode are blocked to protect the publishing session.
- Tasks 3 and 5 passed independent hosting, registration rollback, ownership, natural completion and explicit ending checks. Cleanup retries now verify that the registration is absent if a previous response was lost.
- Task 4 passed client selection tests and isolated PostgreSQL checks for public visibility and owner-only management. Apply supabase/migrations/202612140001_joinable_games.sql before using Find Games against an existing backend. The shipped host profile allows loopback only. Remote clients require a reachable address and appropriate allowed IPs.
- Tasks 6 and 7 passed snapshot and recovery checks. A separate process exited abruptly with two local hosts and a simulated directory. A fresh process recovered one game while the other remained available. Saved player IDs are reserved. Reconnect credentials are process-local, so returning players cannot reclaim prior characters automatically.

Live cross-machine play, live Supabase deployment and the full set of graphical tool shortcuts remain unverified.
