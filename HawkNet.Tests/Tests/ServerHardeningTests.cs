using System.Net;
using System.Text.Json;
using HawkNet.Core.Server;
using HawkNet.Core.Shared;
using HawkNet.Core.Client;
using HawkNet.CoreUx.Client.World;
using HawkNet.Game.GameState.Match;
using Xunit;

namespace HawkNet.Tests;

public class ServerHardeningTests
{
    /// <summary>Rejects directory addresses that cannot identify a destination host.</summary>
    [Theory]
    [InlineData("0.0.0.0")]
    [InlineData("::")]
    [InlineData("https://games.example.org")]
    [InlineData("games.example.org:3000")]
    public void RejectsInvalidAdvertisedHosts(string host)
    {
        var config = new GameHostConfig { Server = new ServerSettings { AdvertisedHost = host } };
        Assert.Contains(ServerConfiguration.Validate(config).Errors, error => error.Contains("AdvertisedHost"));
    }

    /// <summary>Verifies address overrides and existing concrete and wildcard defaults.</summary>
    [Fact]
    public void AdvertisedHostIsIndependentOfBindAddress()
    {
        var settings = new ServerSettings();
        Assert.Equal("127.0.0.1", ServerConfiguration.ResolveAdvertisedHost(settings, IPAddress.Loopback));
        Assert.Equal(Environment.MachineName, ServerConfiguration.ResolveAdvertisedHost(settings, IPAddress.IPv6Any));
        settings = settings with { AdvertisedHost = "games.example.org" };
        Assert.Equal("games.example.org", ServerConfiguration.ResolveAdvertisedHost(settings, IPAddress.Any));
    }

    /// <summary>Verifies that server configuration resolves localhost and CIDR ranges.</summary>
    [Fact]
    public void ConfigurationResolvesLocalhostAndCidr()
    {
        Assert.True(ServerConfiguration.TryResolveBindAddress("localhost", out IPAddress? address));
        Assert.Equal(IPAddress.Loopback, address);
        Assert.True(IpNetwork.TryParse("192.168.4.0/24", out IpNetwork network));
        Assert.True(network.Contains(IPAddress.Parse("192.168.4.99")));
        Assert.False(network.Contains(IPAddress.Parse("192.168.5.1")));
    }

    /// <summary>Verifies that server configuration accepts UDP and rejects unknown transports and malformed JSON.</summary>
    [Fact]
	public void ConfigurationAcceptsUdpAndRejectsUnknownTransportAndInvalidJson()
	{
		var udpConfig = new GameHostConfig { Networking = new NetworkingSettings { Protocol = TransportProtocol.Udp } };
		Assert.True(ServerConfiguration.Validate(udpConfig).IsValid);
		var invalidTransport = new GameHostConfig { Networking = new NetworkingSettings { Protocol = (TransportProtocol)999 } };
		Assert.Contains(ServerConfiguration.Validate(invalidTransport).Errors, error => error.Contains("not supported"));

        string path = Path.Combine(Path.GetTempPath(), $"hawknet-invalid-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, "{ nope");
            Assert.Throws<InvalidOperationException>(() => ServerConfiguration.Load(path));
        }
        finally { File.Delete(path); }
    }

    /// <summary>Verifies that the server inbox respects its capacity and preserves execution order.</summary>
    [Fact]
    public void ExecutionSchedulerIsBoundedAndPreservesOrder()
    {
        var scheduler = new ServerExecutionScheduler(2);
        var observed = new List<long>();
        Assert.True(scheduler.TryEnqueue(Command(1)));
        Assert.True(scheduler.TryEnqueue(Command(2)));
        Assert.False(scheduler.TryEnqueue(Command(3)));

        int count = scheduler.Drain(10, (command, _) =>
        {
            observed.Add(command.Sequence);
            return Task.CompletedTask;
        });

        Assert.Equal(2, count);
        Assert.Equal([1L, 2L], observed);
        Assert.Equal(1, scheduler.Metrics.Rejected);
        Assert.Equal(2, scheduler.Metrics.HighWaterMark);
    }

    /// <summary>Verifies that entity updates preserve map topology and selection.</summary>
    [Fact]
    public void WorldSnapshotUpdatesEntitiesWithoutRebuildingTopologyOrSelection()
    {
        var world = new WorldViewModel();
        world.ApplySnapshot(World(1, 1, 10));
        WorldTileViewModel tile = Assert.Single(world.Tiles);
        WorldEntityViewModel entity = Assert.Single(world.Entities);
        world.SelectEntity(entity);

        world.ApplySnapshot(World(1, 2, 20));

        Assert.Same(tile, Assert.Single(world.Tiles));
        Assert.Same(entity, Assert.Single(world.Entities));
        Assert.Same(entity, world.SelectedEntity);
        Assert.Equal(20, entity.WorldX);
    }

    /// <summary>Verifies that the match module can run with only its core dependencies.</summary>
    [Fact]
    public async Task MatchModuleCanRunWithCoreOnly()
    {
        int port = GetAvailablePort();
        var config = new GameHostConfig
        {
            Server = new ServerSettings { Host = "127.0.0.1", Port = port, LogLevel = "Error" },
            Modules = new ModuleSettings { Services = ["core"], GameStates = ["match"] },
            GameMode = new GameModeSettings { InitialStateId = "match", States = [new GameModeStateSettings { Id = "match" }] },
            Match = new MatchSettings { Phases = [new MatchPhaseSettings { PhaseId = "match", Seconds = -1 }] }
        };
        var host = HawkNetServer.Create(config);
        try
        {
            await host.BeginAsync();
            Assert.IsType<MatchState>(host.ActiveGameState);
            Assert.Null(host.Diagnostics);
            Assert.False(host.Services.TryGet<ChatService>(out _));
        }
        finally { await host.StopAsync(); }
    }

	/// <summary>Verifies that an idle connection is closed before authentication.</summary>
	[Fact]
	public async Task ConnectionManagerClosesIdleUnauthenticatedConnection()
	{
		int port = GetAvailablePort();
		var config = new GameHostConfig
		{
			Server = new ServerSettings { Host = "127.0.0.1", Port = port, AllowedIPs = [] },
			Security = new SecuritySettings { HandshakeTimeoutSeconds = 1 }
		};
		var manager = new ConnectionManager(config);
		await manager.StartAsync();
		try
		{
			using var client = new System.Net.Sockets.TcpClient();
			await client.ConnectAsync(IPAddress.Loopback, port);
			using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
			byte[] buffer = new byte[1];
			int read = await client.GetStream().ReadAsync(buffer, timeout.Token);
			Assert.Equal(0, read);
		}
		finally { await manager.StopAsync(); }
	}

	/// <summary>Verifies that a UDP client can handshake, exchange packets, and reconnect.</summary>
	[Fact]
	public async Task UdpClientAndServerHandshakeSendAndReconnect()
	{
		int port = GetAvailableUdpPort();
		var serverConfig = new GameHostConfig
		{
			Server = new ServerSettings
			{
				Host = "127.0.0.1",
				Port = port,
				AllowedIPs = [],
				HeartbeatIntervalSeconds = 1,
				HeartbeatTimeoutSeconds = 5
			},
			Networking = new NetworkingSettings { Protocol = TransportProtocol.Udp },
			Diagnostics = new DiagnosticsSettings { EnableConsoleLogging = false }
		};
		GameHost host = HawkNetServer.Create(serverConfig);
		var client = new GameClient(new GameClientConfig
		{
			Server = new GameClientServerSettings { Host = "127.0.0.1", Port = port },
			Networking = new GameClientNetworkingSettings
			{
				Protocol = TransportProtocol.Udp,
				HeartbeatIntervalSeconds = 1
			}
		});
		using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));

		try
		{
			await host.BeginAsync();
			await client.ConnectAsync(timeout.Token);
			int playerId = Assert.IsType<int>(client.PlayerId);
			Assert.True(client.IsConnected);
			Assert.IsType<UdpClientTransport>(client.Transport);

			await client.SendHeaderOnlyPacketAsync(PacketType.HeartBeat, timeout.Token);
			await client.ReconnectAsync(timeout.Token);

			Assert.Equal(playerId, client.PlayerId);
			Assert.True(client.IsConnected);
		}
		finally
		{
			await client.DisconnectAsync();
			await host.StopAsync();
			client.Dispose();
		}
	}

	/// <summary>Verifies that a datagram containing multiple frames or a truncated frame is rejected.</summary>
	[Fact]
	public void DatagramParserRejectsMultipleOrTruncatedFramedPackets()
	{
		byte[] packet = SignalShared.BuildHeaderOnlyPacket(PacketType.HeartBeat);
		Assert.True(SignalShared.ReadNetworkDatagram(packet).Success);

		Assert.False(SignalShared.ReadNetworkDatagram(packet[..^1]).Success);
		Assert.False(SignalShared.ReadNetworkDatagram([.. packet, 0]).Success);
	}

    private static InboundServerCommand Command(long sequence) =>
        new(sequence, sequence, 1, 4, PacketType.PlayerInput, [], DateTime.UtcNow);

    private static WorldSnapshot World(long topology, long entities, float x) => new()
    {
        RegionId = "region", TopologyRevision = topology, EntityRevision = entities,
        Tiles = [new WorldTileSnapshot { Id = "tile" }],
        Entities = [new WorldEntitySnapshot { Id = "entity", WorldX = x, ServerUpdatedAtUtc = DateTime.UtcNow }]
    };

    private static int GetAvailablePort()
    {
        var listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

	private static int GetAvailableUdpPort()
	{
		using var client = new System.Net.Sockets.UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
		return ((IPEndPoint)client.Client.LocalEndPoint!).Port;
	}
}
