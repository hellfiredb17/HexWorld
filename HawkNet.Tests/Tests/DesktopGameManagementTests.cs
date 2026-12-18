using System.Net;
using System.Net.Sockets;
using ClanIronSim.HawkNet.Hosting;
using ClanIronSim.CoreUx.Client;
using System.Text.Json.Nodes;
using HawkNet.Core.Client;
using System.Text.Json;
using HawkNet.Backend;
using HawkNet.Core.Server;
using HawkNet.Desktop.Services;
using Xunit;

namespace HawkNet.Tests;

public sealed partial class DesktopGameManagementTests
{
    /// <summary>Verifies a stale registration cannot conceal heartbeat failures or an expired login.</summary>
    [Fact]
    public async Task PublicationReflectsHeartbeatFailuresAndRecovery()
    {
        string root = Directory.CreateTempSubdirectory().FullName;
        string profile = Path.Combine(root, "server.json");
        string source = Path.Combine(AppContext.BaseDirectory, "../../../../Desktop/Config/game-server.json");
        var config = JsonNode.Parse(await File.ReadAllTextAsync(source))!;
        config["Server"]!["DirectoryHeartbeatSeconds"] = 1;
        await File.WriteAllTextAsync(profile, config.ToJsonString());
        var session = new Session();
        var games = new DesktopGameManagement(() => session, profile, root);
        try
        {
            int attempt = 0;
            session.OnHeartbeat = () => Interlocked.Increment(ref attempt) switch
            {
                1 or 2 => new ResponseStatus(false, "Unavailable"),
                3 => throw new OperatorSignInRequiredException(),
                _ => new ResponseStatus(true, "")
            };
            var id = await games.CreateAsync("Health test");
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(12));
            foreach (var expected in new[] { GamePublicationStatus.Published, GamePublicationStatus.Delayed,
                GamePublicationStatus.Failed, GamePublicationStatus.AuthenticationRequired, GamePublicationStatus.Published })
            {
                while ((await games.ListLocalAsync(deadline.Token)).Single().Publication != expected)
                {
                    await Task.Delay(20, deadline.Token);
                }
                Assert.True(session.Rows.ContainsKey(id));
            }
        }
        finally
        {
            await games.ShutdownAsync();
            Directory.Delete(root, true);
        }
    }

    /// <summary>Rejects invalid directory timer intervals independently of transport heartbeats.</summary>
    [Fact]
    public void DirectoryTimersAreValidated()
    {
        var config = ServerConfiguration.Load(Path.Combine(AppContext.BaseDirectory, "../../../../Desktop/Config/game-server.json"));
        Assert.Equal(30, config.Server.DirectoryHeartbeatSeconds);
        Assert.Equal(10, config.Server.DirectoryRefreshSeconds);
        Assert.False(ServerConfiguration.Validate(config with { Server = config.Server with { DirectoryRefreshSeconds = 0 } }).IsValid);
        Assert.False(ServerConfiguration.Validate(config with { Server = config.Server with { DirectoryHeartbeatSeconds = -1 } }).IsValid);
        Assert.False(ServerConfiguration.Validate(config with { Server = config.Server with { DirectoryHeartbeatSeconds = 61 } }).IsValid);
    }

    /// <summary>Checks headless recovery on a new UDP port, including a failed bind and retry.</summary>
    [Fact]
    public async Task HeadlessGameUsesProfileTransportAndRetainsSnapshotOnBindFailure()
    {
        Assert.DoesNotContain(typeof(GameManagement).Assembly.GetReferencedAssemblies(),
            reference => reference.Name!.Contains("Avalonia") || reference.Name.Contains("Desktop") || reference.Name.Contains("CoreUx"));
        string root = Directory.CreateTempSubdirectory().FullName;
        string profile = Path.Combine(root, "server.json");
        var owner = new Session();
        var first = new GameManagement(() => owner, profile, root, useProfileNetwork: true);
        var second = new GameManagement(() => owner, profile, root, useProfileNetwork: true);
        try
        {
            string source = Path.Combine(AppContext.BaseDirectory, "../../../../ClanIronSim.CommandLine/Config/game-server.json");
            var config = JsonNode.Parse(await File.ReadAllTextAsync(source))!;
            using var tcp = new TcpListener(IPAddress.Loopback, 0);
            tcp.Start();
            int port = ((IPEndPoint)tcp.LocalEndpoint).Port;
            config["Server"]!["Port"] = port;
            config["Networking"]!["Protocol"] = "Udp";
            await File.WriteAllTextAsync(profile, config.ToJsonString());
            var id = await first.CreateAsync("Headless");
            Assert.Equal(port, owner.Rows[id].Port);
            int recoveryPort;
            using (var blocker = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
            {
                recoveryPort = ((IPEndPoint)blocker.Client.LocalEndPoint!).Port;
                await first.ShutdownAsync();
                Assert.Empty(owner.Rows);
                config["Server"]!["Port"] = recoveryPort;
                await File.WriteAllTextAsync(profile, config.ToJsonString());
                await Assert.ThrowsAsync<InvalidOperationException>(() => second.RecoverAsync(id));
                Assert.True(Assert.Single(await second.ListInterruptedAsync()).CanRecover);
                Assert.Empty(owner.Rows);
            }
            await second.RecoverAsync(id);
            Assert.Equal(recoveryPort, owner.Rows[id].Port);
        }
        finally
        {
            await first.ShutdownAsync();
            await second.ShutdownAsync();
            Directory.Delete(root, true);
        }
    }

    /// <summary>Verifies distinct hosted worlds and capacities survive recovery without the original world files.</summary>
    [Fact]
    public async Task SelectedWorldAndCapacitySurviveRecovery()
    {
        string directory = Directory.CreateTempSubdirectory().FullName;
        string worlds = Directory.CreateDirectory(Path.Combine(directory, "Worlds")).FullName;
        string profile = Path.Combine(directory, "profile.json");
        var owner = new Session();
        var first = new DesktopGameManagement(() => owner, profile, directory);
        var second = new DesktopGameManagement(() => owner, profile, directory);
        try
        {
            string original = Path.Combine(AppContext.BaseDirectory, "Resources/WorldData/test_rect_island_worldstate.json");
            var world = JsonNode.Parse(await File.ReadAllTextAsync(original))!;
            string firstPath = Path.Combine(worlds, "a.json");
            await File.WriteAllTextAsync(firstPath, world.ToJsonString());
            world["Id"] = "Other island";
            await File.WriteAllTextAsync(Path.Combine(worlds, "b.json"), world.ToJsonString());
            Assert.Equal("Other island", ClanIronClientMatchRuntime.LoadInstalledWorld(worlds, "Other island").Id);
            Assert.Throws<InvalidDataException>(() => ClanIronClientMatchRuntime.LoadInstalledWorld(worlds, "Missing"));
            var config = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "../../../../Desktop/Config/game-server.json")))!;
            config["ModuleOptions"] = JsonSerializer.SerializeToNode(new { clan_iron = new { WorldStatePath = firstPath } });
            await File.WriteAllTextAsync(profile, config.ToJsonString());
            Assert.Equal(new[] { "a.json", "b.json" }, first.GetCreationOptions().Worlds);
            await Assert.ThrowsAsync<InvalidDataException>(() => first.CreateAsync(new GameCreationSettings("Invalid", "a.json", 0)));
            await Assert.ThrowsAsync<InvalidDataException>(() => first.CreateAsync(new GameCreationSettings("Invalid", "../profile.json", 1)));
            var a = await first.CreateAsync(new GameCreationSettings("Alpha", "a.json", 3, 25));
            var b = await first.CreateAsync(new GameCreationSettings("Beta", "b.json", 7, 50));
            Assert.Equal("test rect island", owner.Rows[a].WorldId);
            Assert.Equal("Other island", owner.Rows[b].WorldId);
            await first.ShutdownAsync();
            Directory.Delete(worlds, true);
            Assert.Throws<DirectoryNotFoundException>(() => ClanIronClientMatchRuntime.LoadInstalledWorld(worlds, "Other island"));
            await second.RecoverAsync(a);
            await second.RecoverAsync(b);
            var restored = (await second.ListLocalAsync()).ToDictionary(row => row.Id);
            Assert.Equal(("test rect island", 3), (restored[a].WorldId, restored[a].MaxPlayers));
            Assert.Equal(("Other island", 7), (restored[b].WorldId, restored[b].MaxPlayers));
        }
        finally
        {
            await first.ShutdownAsync();
            await second.ShutdownAsync();
            Directory.Delete(directory, true);
        }
    }

    /// <summary>Only the owner can save or discard, and a corrupt latest save falls back to the previous version.</summary>
    [Fact]
    public async Task ManualSaveAndDiscardRespectOwnershipAndRetainTwoSnapshots()
    {
        string root = Directory.CreateTempSubdirectory().FullName;
        var owner = new Session();
        var current = owner;
        string profile = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../Desktop/Config/game-server.json"));
        var manager = new DesktopGameManagement(() => current, profile, root);
        var restarted = new DesktopGameManagement(() => current, profile, root);
        try
        {
            var id = await manager.CreateAsync("Save test");
            var initial = Assert.Single(await manager.ListLocalAsync()).LastSavedAt;
            Assert.NotNull(initial);
            current = new Session();
            await Assert.ThrowsAsync<InvalidOperationException>(() => manager.SaveAsync(id));
            current = owner;
            await Assert.ThrowsAsync<InvalidOperationException>(() => manager.DiscardAsync(id));
            await manager.SaveAsync(id);
            Assert.True(Assert.Single(await manager.ListLocalAsync()).LastSavedAt > initial);
            await manager.ShutdownAsync();
            string directory = Path.Combine(root, owner.OwnerId.ToString("N"), id.ToString("N"));
            Assert.Equal(2, Directory.GetFiles(directory, "snapshot*.json").Length);
            await File.WriteAllTextAsync(Path.Combine(directory, "snapshot.json"), "{");
            var fallback = Assert.Single(await restarted.ListInterruptedAsync());
            Assert.True(fallback.CanRecover);
            Assert.NotNull(fallback.Warning);
            await File.WriteAllTextAsync(Path.Combine(directory, "snapshot.previous.json"), "{");
            Assert.False(Assert.Single(await restarted.ListInterruptedAsync()).CanRecover);
            current = new Session();
            await Assert.ThrowsAsync<InvalidOperationException>(() => restarted.DiscardAsync(id));
            current = owner;
            owner.Rows[id] = new("world", "Save test", "localhost", 7777, "tcp");
            owner.FailUnregister = true;
            await Assert.ThrowsAsync<InvalidOperationException>(() => restarted.DiscardAsync(id));
            Assert.False(Assert.Single(await restarted.ListInterruptedAsync()).CanRecover);
            await Assert.ThrowsAsync<InvalidOperationException>(() => restarted.RecoverAsync(id));
            owner.FailUnregister = false;
            await restarted.DiscardAsync(id);
            Assert.Empty(owner.Rows);
            Assert.Empty(await restarted.ListInterruptedAsync());
            Assert.Empty(Directory.GetFiles(directory, "snapshot*.json"));
        }
        finally
        {
            await manager.ShutdownAsync();
            await restarted.ShutdownAsync();
            Directory.Delete(root, true);
        }
    }

    /// <summary>Verifies a client can join the published match and the directory removes it on termination.</summary>
    [Fact]
    public async Task AdvertisedEndpointAcceptsAllowedClientAndDisappearsOnEnd()
    {
        string host = Environment.GetEnvironmentVariable("HAWKNET_TEST_LOCAL_ADDRESS") ?? "127.0.0.1";
        string directory = Directory.CreateTempSubdirectory().FullName;
        string profile = Path.Combine(directory, "profile.json");
        var session = new Session();
        var games = new DesktopGameManagement(() => session, profile, directory);
        try
        {
            string source = Path.Combine(AppContext.BaseDirectory, "../../../../Desktop/Config/game-server.json");
            var settings = JsonNode.Parse(await File.ReadAllTextAsync(source))!;
            var server = settings["Server"]!;
            server["Host"] = "0.0.0.0";
            server["AdvertisedHost"] = host;
            server["AllowedIPs"] = new JsonArray(host);
            await File.WriteAllTextAsync(profile, settings.ToJsonString());
            var id = await games.CreateAsync("Joinable");
            var listing = Assert.Single(await session.ListRunningInstancesAsync(default));
            Assert.Equal(host, listing.Host);
            using var client = new GameClient(listing.Host, listing.Port);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await client.ConnectAsync(timeout.Token);
            Assert.Equal("match", client.CurrentGameStateId);
            await client.DisconnectAsync();
            await games.EndAsync(id);
            Assert.Empty(await session.ListRunningInstancesAsync(default));
            using var disconnected = new TcpClient();
            await Assert.ThrowsAsync<SocketException>(() => disconnected.ConnectAsync(listing.Host, listing.Port));
        }
        finally
        {
            await games.ShutdownAsync();
            Directory.Delete(directory, true);
        }
    }

    /// <summary>Runs concurrent launches, rejects a third publication and checks both original listeners survive.</summary>
    [Fact]
    public async Task FailedPublicationLeavesBothReadyGamesRunning()
    {
        string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var session = new Session();
        string profile = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../Desktop/Config/game-server.json"));
        var games = new DesktopGameManagement(() => session, profile, directory);
        try
        {
            var ids = await Task.WhenAll(games.CreateAsync("First"), games.CreateAsync("Second"));
            Assert.NotEqual(ids[0], ids[1]);
            Assert.Equal(2, session.Rows.Values.Select(row => row.Port).Distinct().Count());
            Assert.Equal("First", session.Rows[ids[0]].ServerName);
            Assert.Equal("test rect island", session.Rows[ids[1]].WorldId);
            await Assert.ThrowsAsync<InvalidOperationException>(() => games.CreateAsync("Rejected"));
            Assert.Equal(2, session.Rows.Count);
            foreach (var row in session.Rows.Values)
            {
                using var client = new TcpClient();
                await client.ConnectAsync(row.Host, row.Port);
            }
            using var rejected = new TcpClient();
            await Assert.ThrowsAsync<SocketException>(() => rejected.ConnectAsync("127.0.0.1", session.RejectedPort));
            await games.ShutdownAsync();
            Assert.Empty(session.Rows);
        }
        finally
        {
            await games.ShutdownAsync();
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, true);
            }
        }
    }

    /// <summary>Verifies owner checks, permanent ending, visible unregister failures and isolation from a second running host.</summary>
    [Fact]
    public async Task EndChecksOwnerAndRetriesFailedUnregistrationWithoutStoppingAnotherHost()
    {
        string directory = Directory.CreateTempSubdirectory().FullName;
        var owner = new Session();
        var current = owner;
        string profile = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../Desktop/Config/game-server.json"));
        var games = new DesktopGameManagement(() => current, profile, directory);
        try
        {
            var first = await games.CreateAsync("First");
            var second = await games.CreateAsync("Second");
            var endpoint = owner.Rows[first];
            string marker = Path.Combine(directory, owner.OwnerId.ToString("N"), first.ToString("N"), "ended");
            current = new Session();
            Assert.Empty(await games.ListLocalAsync());
            await Assert.ThrowsAsync<InvalidOperationException>(() => games.EndAsync(first));
            Assert.False(File.Exists(marker));
            using var before = new TcpClient();
            await before.ConnectAsync(endpoint.Host, endpoint.Port);
            current = owner;
            owner.FailUnregister = true;
            owner.HideExpired = true;
            Assert.Empty(await owner.ListRunningInstancesAsync(default));
            Assert.Equal(2, (await games.ListLocalAsync()).Count);
            var failure = await Assert.ThrowsAsync<InvalidOperationException>(() => games.EndAsync(first));
            Assert.Equal("Unregister failed", failure.Message);
            var local = await games.ListLocalAsync();
            Assert.True(local.Single(game => game.Id == first).CleanupPending);
            Assert.False(local.Single(game => game.Id == second).CleanupPending);
            Assert.True(File.Exists(marker));
            using var after = new TcpClient();
            await Assert.ThrowsAsync<SocketException>(() => after.ConnectAsync(endpoint.Host, endpoint.Port));
            owner.FailUnregister = false;
            owner.HideExpired = false;
            await games.EndAsync(first);
            Assert.Equal(second, Assert.Single(await games.ListLocalAsync()).Id);
            Assert.Equal(second, Assert.Single(owner.Rows).Key);
            using var survivor = new TcpClient();
            await survivor.ConnectAsync(owner.Rows[second].Host, owner.Rows[second].Port);
        }
        finally
        {
            owner.FailUnregister = false;
            await games.ShutdownAsync();
            Directory.Delete(directory, true);
        }
    }

    /// <summary>Runs a timed match through natural completion and observes its durable ending and registration removal.</summary>
    [Fact]
    public async Task NaturalCompletionPermanentlyEndsAndUnregistersHost()
    {
        string directory = Directory.CreateTempSubdirectory().FullName;
        string sourceProfile = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../Desktop/Config/game-server.json"));
        var config = ServerConfiguration.Load(sourceProfile);
        config = config with
        {
            Match = config.Match with { Phases = [new MatchPhaseSettings { PhaseId = "match", Seconds = 2 }] }
        };
        string profile = Path.Combine(directory, "profile.json");
        await File.WriteAllTextAsync(profile, JsonSerializer.Serialize(config));
        var owner = new Session();
        var games = new DesktopGameManagement(() => owner, profile, directory);
        try
        {
            var id = await games.CreateAsync("Timed");
            Assert.Equal(id, await owner.Unregistered.Task.WaitAsync(TimeSpan.FromSeconds(15)));
            Assert.True(File.Exists(Path.Combine(directory, owner.OwnerId.ToString("N"), id.ToString("N"), "ended")));
            Assert.Empty(owner.Rows);
        }
        finally
        {
            await games.ShutdownAsync();
            Directory.Delete(directory, true);
        }
    }

    /// <summary>Verifies the initial publication, each game's save interval and cleanup after a final write failure.</summary>
    [Fact]
    public async Task SnapshotIntervalsAndShutdownAreIndependent()
    {
        string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var session = new Session();
        string profile = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../Desktop/Config/game-server.json"));
        var games = new DesktopGameManagement(() => session, profile, directory);
        string GameDirectory(Guid id) => Path.Combine(directory, session.OwnerId.ToString("N"), id.ToString("N"));
        session.OnRegister = id => Assert.True(File.Exists(Path.Combine(GameDirectory(id), "snapshot.json")));
        try
        {
            Guid fast = await games.CreateAsync("Fast", 1);
            Guid slow = await games.CreateAsync("Slow");
            string fastPrevious = Path.Combine(GameDirectory(fast), "snapshot.previous.json");
            string slowPrevious = Path.Combine(GameDirectory(slow), "snapshot.previous.json");
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            while (!File.Exists(fastPrevious))
            {
                await Task.Delay(50, timeout.Token);
            }
            Assert.False(File.Exists(slowPrevious));
            string slowFile = Path.Combine(GameDirectory(slow), "snapshot.json");
            string original = await File.ReadAllTextAsync(slowFile);
            Directory.CreateDirectory(slowPrevious);
            await Assert.ThrowsAsync<AggregateException>(() => games.ShutdownAsync());
            Assert.Equal(original, await File.ReadAllTextAsync(slowFile));
            Assert.Empty(session.Rows);
            Assert.False(games.HasRunningGames);
            using var latest = System.Text.Json.JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(GameDirectory(fast), "snapshot.json")));
            using var prior = System.Text.Json.JsonDocument.Parse(await File.ReadAllTextAsync(fastPrevious));
            Assert.True(latest.RootElement.GetProperty("SavedAt").GetDateTimeOffset() > prior.RootElement.GetProperty("SavedAt").GetDateTimeOffset());
            Assert.Equal(session.OwnerId, latest.RootElement.GetProperty("OwnerId").GetGuid());
        }
        finally
        {
            await games.ShutdownAsync();
            Directory.Delete(directory, true);
        }
    }

    /// <summary>Restores one interrupted game and leaves other owners, active games and ended games out of the list.</summary>
    [Fact]
    public async Task RecoverySelectsOneGameAndExcludesActiveAndEndedGames()
    {
        string directory = Directory.CreateTempSubdirectory().FullName;
        var owner = new Session();
        var current = owner;
        string profile = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../Desktop/Config/game-server.json"));
        var firstHost = new DesktopGameManagement(() => current, profile, directory);
        var secondHost = new DesktopGameManagement(() => current, profile, directory);
        try
        {
            var first = await firstHost.CreateAsync("First");
            var other = await firstHost.CreateAsync("Other");
            var ended = await firstHost.CreateAsync("Ended");
            var stale = owner.Rows[first];
            await firstHost.EndAsync(ended);
            Assert.Empty(await secondHost.ListInterruptedAsync());
            await firstHost.ShutdownAsync();
            Assert.Equal(2, (await secondHost.ListInterruptedAsync()).Count);
            current = new Session();
            Assert.Empty(await secondHost.ListInterruptedAsync());
            current = owner;
            owner.Rows.Add(first, stale);
            owner.HideExpired = true;
            owner.FailUnregister = true;
            await Assert.ThrowsAsync<InvalidOperationException>(() => secondHost.RecoverAsync(first));
            owner.FailUnregister = false;
            await secondHost.RecoverAsync(first);
            Assert.Equal(first, Assert.Single(owner.Rows).Key);
            Assert.Equal(other, Assert.Single(await secondHost.ListInterruptedAsync()).Id);
        }
        finally
        {
            await firstHost.ShutdownAsync();
            await secondHost.ShutdownAsync();
            Directory.Delete(directory, true);
        }
    }

    /// <summary>Reserves a disconnected player's only slot until timeout, allowing verified reentry.</summary>
    [Fact]
    public async Task OneSlotGameReservesOnlyUntilExpiry()
    {
        string root = Directory.CreateTempSubdirectory().FullName;
        string profile = Path.Combine(root, "profile.json");
        var config = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "../../../../Desktop/Config/game-server.json")))!;
        config["Server"]!["SessionTimeoutSeconds"] = 3;
        config["Server"]!["HeartbeatIntervalSeconds"] = 1;
        await File.WriteAllTextAsync(profile, config.ToJsonString());
        var session = new TicketSession();
        var host = new DesktopGameManagement(() => session, profile, root);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        try
        {
            var game = await host.CreateAsync(new GameCreationSettings("Solo", host.GetCreationOptions().DefaultWorld, 1));
            async Task<GameCapacity> WaitForCapacityAsync(int active, int reserved, int registered)
            {
                while (true)
                {
                    var capacity = (await host.ListLocalAsync(timeout.Token)).Single().Capacity!;
                    if (capacity.ActivePlayers == active && capacity.ReservedSlots == reserved && capacity.RegisteredPlayers == registered)
                    {
                        return capacity;
                    }
                    await Task.Delay(10, timeout.Token);
                }
            }
            var initial = await WaitForCapacityAsync(0, 0, 0);
            Assert.Equal(1, initial.MaxPlayers);
            Assert.True(initial.MaxConnections > initial.MaxPlayers);
            Assert.Equal(1, initial.OpenSpawns);
            Assert.Equal(1, initial.TotalSpawns);
            var player = Guid.NewGuid();
            var stranger = Guid.NewGuid();
            var row = session.Rows[game];
            GameClient Client(Guid account)
            {
                return new GameClient(new GameClientConfig
                {
                    Server = new GameClientServerSettings { Host = row.Host, Port = row.Port },
                    JoinTicket = session.Grant(game, account)
                });
            }
            using var original = Client(player);
            await original.ConnectAsync(timeout.Token);
            int id = original.PlayerId!.Value;
            var occupied = await WaitForCapacityAsync(1, 0, 1);
            Assert.Equal(1, occupied.Connections);
            Assert.Equal(0, occupied.OpenSpawns);
            Assert.True(occupied.OpenNearby > 0);
            await original.DisconnectAsync();
            await WaitForCapacityAsync(0, 1, 1);
            using var rejected = Client(stranger);
            await Assert.ThrowsAnyAsync<Exception>(() => rejected.ConnectAsync(timeout.Token));
            using var returning = Client(player);
            await returning.ConnectAsync(timeout.Token);
            Assert.Equal(id, returning.PlayerId);
            await WaitForCapacityAsync(1, 0, 1);
            await returning.DisconnectAsync();
            await Task.Delay(TimeSpan.FromSeconds(5), timeout.Token);
            using var admitted = Client(stranger);
            await admitted.ConnectAsync(timeout.Token);
            Assert.NotEqual(id, admitted.PlayerId);
            await WaitForCapacityAsync(1, 0, 2);
        }
        finally
        {
            await host.ShutdownAsync();
            Directory.Delete(root, true);
        }
    }

    /// <summary>Reopens the saved player slot only for a newly authenticated account after the game restarts.</summary>
    [Fact]
    public async Task RestoredPlayerRequiresFreshAccountProof()
    {
        string root = Directory.CreateTempSubdirectory().FullName;
        string profile = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../Desktop/Config/game-server.json"));
        var session = new TicketSession();
        var first = new DesktopGameManagement(() => session, profile, root);
        var restored = new DesktopGameManagement(() => session, profile, root);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        try
        {
            var game = await first.CreateAsync("Authenticated");
            var player = Guid.NewGuid();
            GameClient Client(Guid? ticket)
            {
                var row = session.Rows[game];
                return new GameClient(new GameClientConfig
                {
                    Server = new GameClientServerSettings { Host = row.Host, Port = row.Port },
                    JoinTicket = ticket
                });
            }
            var proof = session.Grant(game, player);
            using var original = Client(proof);
            await original.ConnectAsync(timeout.Token);
            int id = original.PlayerId!.Value;
            await original.DisconnectAsync();
            await Assert.ThrowsAnyAsync<Exception>(() => original.ReconnectAsync(timeout.Token));
            await first.ShutdownAsync();
            await restored.RecoverAsync(game);
            foreach (Guid? denied in new Guid?[] { null, proof, Guid.NewGuid(), session.Grant(Guid.NewGuid(), player) })
            {
                using var rejected = Client(denied);
                await Assert.ThrowsAnyAsync<Exception>(() => rejected.ConnectAsync(timeout.Token));
                Assert.False(rejected.IsConnected);
            }
            using var other = Client(session.Grant(game, Guid.NewGuid()));
            await other.ConnectAsync(timeout.Token);
            Assert.NotEqual(id, other.PlayerId);
            using var returning = Client(session.Grant(game, player));
            await returning.ConnectAsync(timeout.Token);
            Assert.Equal(id, returning.PlayerId);
            using var duplicate = Client(session.Grant(game, player));
            await Assert.ThrowsAnyAsync<Exception>(() => duplicate.ConnectAsync(timeout.Token));
            Assert.False(duplicate.IsConnected);
            Assert.True(returning.IsConnected);
            await restored.SaveAsync(game);
            var path = Path.Combine(root, session.OwnerId.ToString("N"), game.ToString("N"), "snapshot.json");
            var snapshot = JsonSerializer.Deserialize<HostedGameSnapshot>(await File.ReadAllTextAsync(path))!;
            var simulation = ClanIronSim.GameOverlord.RestoreSnapshot(snapshot.SimulationJson);
            Assert.True(simulation.TryGetPlayerNavigator(id, out _));
            Assert.Equal(id, snapshot.Accounts![player]);
        }
        finally
        {
            await first.ShutdownAsync();
            await restored.ShutdownAsync();
            Directory.Delete(root, true);
        }
    }

    /// <summary>Renewal republishes the original game and connected account when the directory lost its row.</summary>
    [Fact]
    public async Task RenewedOwnerRepublishesOccupiedGame()
    {
        string root = Directory.CreateTempSubdirectory().FullName;
        string profile = Path.Combine(root, "profile.json");
        var config = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "../../../../Desktop/Config/game-server.json")))!;
        config["Server"]!["DirectoryHeartbeatSeconds"] = 1;
        await File.WriteAllTextAsync(profile, config.ToJsonString());
        var original = new TicketSession { OnHeartbeat = () => throw new OperatorSignInRequiredException() };
        var renewed = new CapacitySession { OwnerId = original.OwnerId };
        Session current = original;
        var games = new DesktopGameManagement(() => Volatile.Read(ref current), profile, root);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        try
        {
            var id = await games.CreateAsync("Renewal");
            var key = original.Rows[id];
            var player = Guid.NewGuid();
            using var client = new GameClient(new GameClientConfig
            {
                Server = new GameClientServerSettings { Host = key.Host, Port = key.Port },
                JoinTicket = original.Grant(id, player)
            });
            await client.ConnectAsync(deadline.Token);
            while ((await games.ListLocalAsync(deadline.Token)).Single().Publication != GamePublicationStatus.AuthenticationRequired)
            {
                await Task.Delay(20, deadline.Token);
            }
            Volatile.Write(ref current, renewed);
            var publication = await renewed.Published.Task.WaitAsync(deadline.Token);
            Assert.Equal(key, renewed.Rows[id]);
            Assert.Equal(1, publication.Connected);
            Assert.Equal(player, Assert.Single(publication.Accounts));
        }
        finally
        {
            await games.ShutdownAsync();
            Directory.Delete(root, true);
        }
    }

    private sealed class CapacitySession : Session, IGameCapacitySession
    {
        internal TaskCompletionSource<(int Connected, Guid[] Accounts)> Published { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Accepts capacity updates only after the game has been registered.</summary>
        public Task<ResponseStatus> PublishCapacityAsync(Guid id, GameInstanceKey key, int connected, Guid[] accounts, CancellationToken token)
        {
            bool registered = Rows.ContainsKey(id);
            if (registered)
            {
                Published.TrySetResult((connected, accounts));
            }
            return Task.FromResult(new ResponseStatus(registered, ""));
        }
    }

    private sealed class TicketSession : Session, IGameTicketSession, IGameRegistrationSession
    {
        private readonly Dictionary<(Guid, Guid), Guid> _claims = new();
        private readonly Dictionary<Guid, HashSet<Guid>> _rosters = new();

        /// <inheritdoc/>
        public Task<int> RegisterPlayersAsync(Guid instanceId, Guid[] players, CancellationToken token)
        {
            lock (_rosters)
            {
                if (!_rosters.TryGetValue(instanceId, out var accounts))
                {
                    accounts = new HashSet<Guid>();
                    _rosters.Add(instanceId, accounts);
                }
                accounts.UnionWith(players);
                return Task.FromResult(accounts.Count);
            }
        }

        internal Guid Grant(Guid game, Guid account)
        {
            var proof = Guid.NewGuid();
            _claims.Add((game, proof), account);
            return proof;
        }

        /// <inheritdoc/>
        public Task<Guid> IssueGameTicketAsync(Guid instanceId, CancellationToken token) => throw new NotSupportedException();

        /// <inheritdoc/>
        public Task<Guid?> ConsumeGameTicketAsync(Guid instanceId, Guid ticket, CancellationToken token) =>
            Task.FromResult<Guid?>(_claims.Remove((instanceId, ticket), out var player) ? player : null);
    }

    private class Session : IHostedGameSession
    {
        public Guid OwnerId { get; init; } = Guid.NewGuid();
        internal Action<Guid>? OnRegister { get; set; }
        internal Func<ResponseStatus>? OnHeartbeat { get; set; }
        internal Dictionary<Guid, GameInstanceKey> Rows { get; } = new();
        internal int RejectedPort { get; private set; }
        internal bool HideExpired { get; set; }
        internal bool FailUnregister { get; set; }
        internal TaskCompletionSource<Guid> Unregistered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <inheritdoc/>
        public Task<ResponseStatus> RegisterAsync(Guid instanceId, GameInstanceKey key, int capacity, CancellationToken token)
        {
            if (key.ServerName == "Rejected")
            {
                RejectedPort = key.Port;
                return Task.FromResult(new ResponseStatus(false, "Rejected"));
            }
            OnRegister?.Invoke(instanceId);
            Rows.Add(instanceId, key);
            return Task.FromResult(new ResponseStatus(true, ""));
        }

        /// <inheritdoc/>
        public Task<ResponseStatus> UnregisterAsync(Guid instanceId, GameInstanceKey key, CancellationToken token)
        {
            if (FailUnregister)
            {
                return Task.FromResult(new ResponseStatus(false, "Unregister failed"));
            }
            bool removed = !Rows.TryGetValue(instanceId, out var row) || (row == key && Rows.Remove(instanceId));
            Unregistered.TrySetResult(instanceId);
            return Task.FromResult(new ResponseStatus(removed, ""));
        }

        /// <inheritdoc/>
        public Task<ResponseStatus> HeartbeatAsync(Guid instanceId, GameInstanceKey key, int players, CancellationToken token) =>
            Task.FromResult(OnHeartbeat?.Invoke() ?? new ResponseStatus(Rows.ContainsKey(instanceId), ""));

        /// <inheritdoc/>
        public Task<IReadOnlyList<RunningInstance>> ListRunningInstancesAsync(CancellationToken token) =>
            Task.FromResult<IReadOnlyList<RunningInstance>>(Rows.Where(_ => !HideExpired).Select(pair => new RunningInstance(pair.Key, pair.Value.WorldId, pair.Value.ServerName, pair.Value.Host, pair.Value.Port, pair.Value.Transport, 0, 8)).ToArray());

        /// <inheritdoc/>
        public Task SignOutAsync(CancellationToken token) => Task.CompletedTask;
    }
}
