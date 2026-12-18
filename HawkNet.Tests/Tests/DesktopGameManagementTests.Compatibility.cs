using System.Text.Json;
using System.Text.Json.Nodes;
using ClanIronSim.HawkNet.Hosting;
using HawkNet.Core.Client;
using HawkNet.Desktop.Services;
using Xunit;

namespace HawkNet.Tests;

public sealed partial class DesktopGameManagementTests
{
    /// <summary>Upgrades historical checkpoints without granting unverified characters to new accounts.</summary>
    [Theory]
    [InlineData("legacy", false)]
    [InlineData("verified", true)]
    [InlineData("verified", false)]
    public async Task SnapshotCompatibilityRestoresHistoricalGame(string fixture, bool verified)
    {
        using var files = new HistoricalGame(fixture);
        var save = files.Save;
        if (fixture == "verified" && !verified)
        {
            // A populated pre-account world with a stale allocator must still reserve its character.
            var json = JsonNode.Parse(files.Original)!;
            json.AsObject().Remove("Accounts");
            json["Config"]!["Server"]!["NextPlayerIdStart"] = 1000;
            File.WriteAllText(files.Current, json.ToJsonString());
        }
        var source = File.ReadAllBytes(files.Current);
        var session = new TicketSession { OwnerId = save.OwnerId };
        var games = new DesktopGameManagement(() => session, runtimeDirectory: files.Root);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        try
        {
            await games.RecoverAsync(save.InstanceId, deadline.Token);
            Assert.Equal(source, File.ReadAllBytes(files.Previous));
            var row = session.Rows[save.InstanceId];
            var player = verified ? Assert.Single(save.Accounts!).Key : Guid.NewGuid();
            using var client = new GameClient(new GameClientConfig
            {
                Server = new GameClientServerSettings { Host = row.Host, Port = row.Port },
                JoinTicket = session.Grant(save.InstanceId, player)
            });
            await client.ConnectAsync(deadline.Token);
            Assert.Equal(fixture == "verified" && !verified ? 1001 : 1000, client.PlayerId);
            await games.SaveAsync(save.InstanceId, deadline.Token);
            var upgraded = JsonSerializer.Deserialize<HostedGameSnapshot>(File.ReadAllText(files.Current))!;
            Assert.Equal(save.InstanceId, upgraded.InstanceId);
            Assert.Equal(save.OwnerId, upgraded.OwnerId);
            Assert.Equal(save.Key.WorldId, upgraded.Key.WorldId);
            Assert.Equal(save.SnapshotIntervalSeconds, upgraded.SnapshotIntervalSeconds);
            Assert.Equal(save.Config.Server.MaxPlayers, upgraded.Config.Server.MaxPlayers);
            Assert.Equal(client.PlayerId, Assert.Single(upgraded.Accounts!).Value);
            Assert.Equal(player, Assert.Single(upgraded.Accounts!).Key);
            var simulation = ClanIronSim.GameOverlord.RestoreSnapshot(upgraded.SimulationJson);
            Assert.True(simulation.CurrentTick >= ClanIronSim.GameOverlord.RestoreSnapshot(save.SimulationJson).CurrentTick);
            if (fixture == "verified")
            {
                Assert.True(simulation.TryGetPlayerNavigator(1000, out var navigator));
                Assert.Equal("player_1000_nav", navigator!.Id);
            }
        }
        finally
        {
            await games.ShutdownAsync();
        }
    }

    /// <summary>Protects both generations when recovery is rejected and only rotates after successful publication.</summary>
    [Theory]
    [InlineData("future")]
    [InlineData("future-backup")]
    [InlineData("corrupt")]
    [InlineData("phase")]
    [InlineData("elapsed")]
    [InlineData("duplicate")]
    [InlineData("rejected")]
    public async Task SnapshotCompatibilityPreservesSources(string scenario)
    {
        using var files = new HistoricalGame("verified");
        var save = files.Save;
        var session = new TicketSession { OwnerId = save.OwnerId };
        var games = new DesktopGameManagement(() => session, runtimeDirectory: files.Root);
        File.Copy(files.Current, files.Previous);
        if (scenario.StartsWith("future", StringComparison.Ordinal))
        {
            File.WriteAllText(scenario == "future" ? files.Current : files.Previous, """{"Version":2,"Config":"new format"}""");
        }
        else if (scenario == "corrupt")
        {
            File.WriteAllText(files.Current, "{");
        }
        else if (scenario != "rejected")
        {
            var json = JsonNode.Parse(files.Original)!;
            if (scenario == "duplicate")
            {
                json["Accounts"]![Guid.NewGuid().ToString()] = 1000;
            }
            else if (scenario == "phase")
            {
                json["Phase"]!["Index"] = 999;
            }
            else
            {
                json["Phase"]!["Elapsed"] = "-00:01:00";
            }
            File.WriteAllText(files.Current, json.ToJsonString());
        }
        var current = File.ReadAllBytes(files.Current);
        var previous = File.ReadAllBytes(files.Previous);
        try
        {
            var row = Assert.Single(await games.ListInterruptedAsync());
            if (scenario.StartsWith("future", StringComparison.Ordinal))
            {
                Assert.False(row.CanRecover);
                Assert.Contains("newer host", row.Warning);
                await Assert.ThrowsAsync<InvalidDataException>(() => games.RecoverAsync(save.InstanceId));
            }
            else
            {
                Assert.True(row.CanRecover);
                Assert.Equal(scenario != "rejected", row.Warning is not null);
                session.OnRegister = _ => throw new InvalidOperationException("Offline");
                var error = await Assert.ThrowsAsync<InvalidOperationException>(() => games.RecoverAsync(save.InstanceId));
                Assert.Equal("Offline", error.Message);
            }
            Assert.Empty(session.Rows);
            Assert.Equal(current, File.ReadAllBytes(files.Current));
            Assert.Equal(previous, File.ReadAllBytes(files.Previous));
            if (scenario == "corrupt")
            {
                session.OnRegister = null;
                await games.RecoverAsync(save.InstanceId);
                Assert.Equal(previous, File.ReadAllBytes(files.Previous));
                Assert.Equal(save.InstanceId, JsonSerializer.Deserialize<HostedGameSnapshot>(File.ReadAllText(files.Current))!.InstanceId);
            }
        }
        finally
        {
            await games.ShutdownAsync();
        }
    }

    private sealed class HistoricalGame : IDisposable
    {
        internal string Root { get; } = Directory.CreateTempSubdirectory().FullName;
        internal string Original { get; }
        internal HostedGameSnapshot Save { get; }
        internal string Current { get; }
        internal string Previous { get; }

        internal HistoricalGame(string fixture)
        {
            Original = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "../../../Fixtures/Snapshots", fixture + ".json"));
            Save = JsonSerializer.Deserialize<HostedGameSnapshot>(Original)!;
            var folder = Directory.CreateDirectory(Path.Combine(Root, Save.OwnerId.ToString("N"), Save.InstanceId.ToString("N")));
            Current = Path.Combine(folder.FullName, "snapshot.json");
            Previous = Path.Combine(folder.FullName, "snapshot.previous.json");
            File.WriteAllText(Current, Original);
        }

        /// <summary>Removes only this test's temporary game files.</summary>
        public void Dispose() => Directory.Delete(Root, true);
    }
}
