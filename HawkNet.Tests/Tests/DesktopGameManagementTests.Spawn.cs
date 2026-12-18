using System.Text.Json.Nodes;
using ClanIronSim.CoreUx.Client;
using HawkNet.Core;
using HawkNet.Core.Client;
using HawkNet.Desktop.Services;
using Xunit;

namespace HawkNet.Tests;

public sealed partial class DesktopGameManagementTests
{
    /// <summary>Reports admission over the same authenticated connection as the desktop match runtime.</summary>
    [Theory]
    [InlineData(0, 1)]
    [InlineData(3, 0)]
    public async Task SpawnAdmissionOverTcp(int radius, int expectedPosition)
    {
        string root = Directory.CreateTempSubdirectory().FullName;
        string profile = Path.Combine(root, "server.json");
        var source = Path.Combine(AppContext.BaseDirectory, "../../../../Desktop/Config/game-server.json");
        var config = JsonNode.Parse(await File.ReadAllTextAsync(source))!;
        config["ModuleOptions"]!["clan_iron"]!["SpawnSearchRadius"] = radius;
        config["Server"]!["MaxPlayers"] = 2;
        await File.WriteAllTextAsync(profile, config.ToJsonString());
        var owner = new TicketSession();
        var games = new DesktopGameManagement(() => owner, profile, root);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var token = timeout.Token;
        try
        {
            var game = await games.CreateAsync("Spawn", token: token);
            var row = owner.Rows[game];
            HawkNetClient Client() => HawkNetClient.Create(new GameClientConfig
            {
                Server = new GameClientServerSettings { Host = row.Host, Port = row.Port },
                JoinTicket = owner.Grant(game, Guid.NewGuid())
            });
            await using var first = Client();
            await first.ConnectAsync(token);
            using var firstRuntime = new ClanIronClientMatchRuntime(first);
            Assert.Equal(0, await firstRuntime.GetQueuePositionAsync(token));
            await using var second = Client();
            await second.ConnectAsync(token);
            using var secondRuntime = new ClanIronClientMatchRuntime(second);
            Assert.Equal(expectedPosition, await secondRuntime.GetQueuePositionAsync(token));
            var capacity = (await games.ListLocalAsync(token)).Single().Capacity!;
            while (capacity.RegisteredPlayers != 2)
            {
                await Task.Delay(20, token);
                capacity = (await games.ListLocalAsync(token)).Single().Capacity!;
            }
            Assert.Equal(2, capacity.Connections);
            Assert.Equal(2 - expectedPosition, capacity.ActivePlayers);
            Assert.Equal(expectedPosition, capacity.WaitingPlayers);
            Assert.Equal(0, capacity.ReservedSlots);
            Assert.Equal(1, capacity.TotalSpawns);
            Assert.Equal(0, capacity.OpenSpawns);
            Assert.Equal(radius > 0, capacity.OpenNearby > 0);
            await using var extra = Client();
            await Assert.ThrowsAnyAsync<Exception>(() => extra.ConnectAsync(token));
            token.ThrowIfCancellationRequested();
            Assert.Equal(2, (await games.ListLocalAsync(token)).Single().Capacity!.RegisteredPlayers);
        }
        finally
        {
            await games.ShutdownAsync();
            Directory.Delete(root, true);
        }
    }
}
