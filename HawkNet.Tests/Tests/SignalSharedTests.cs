using System.Net;
using System.Net.Sockets;
using HawkNet.Core.Shared;
using Xunit;

namespace HawkNet.Tests
{
	public class SignalSharedTests
	{
		/// <summary>Verifies that a framed packet can carry an empty payload.</summary>
		[Fact]
		public void BuildPacketAllowsEmptyPayload()
		{
			var packet = SignalShared.BuildPacket(PacketType.HeartBeat, Array.Empty<byte>());

			ushort length = (ushort)((packet[0] << 8) | packet[1]);
			Assert.Equal(SignalShared.HeaderSize, length);
			Assert.Equal((byte)PacketType.HeartBeat, packet[SignalShared.LengthPrefixSize]);
			Assert.Equal(SignalShared.LengthPrefixSize + SignalShared.HeaderSize, packet.Length);
		}

		/// <summary>Verifies that a header-only packet preserves its type and carries no payload.</summary>
		[Fact]
		public void BuildHeaderOnlyPacketReturnsPacketTypeWithoutPayload()
		{
			var packet = SignalShared.BuildHeaderOnlyPacket(PacketType.HeartBeat);

			ushort length = (ushort)((packet[0] << 8) | packet[1]);
			Assert.Equal(SignalShared.HeaderSize, length);
			Assert.Equal((byte)PacketType.HeartBeat, packet[SignalShared.LengthPrefixSize]);
			Assert.Equal(SignalShared.LengthPrefixSize + SignalShared.HeaderSize, packet.Length);
		}

		/// <summary>Verifies that packet construction rejects a null payload.</summary>
		[Fact]
		public void BuildPacketThrowsForNullPayload()
		{
			Assert.Throws<ArgumentNullException>(() => SignalShared.BuildPacket(PacketType.ChatMessage, null!));
		}

		/// <summary>Verifies that packet construction rejects an oversized payload.</summary>
		[Fact]
		public void BuildPacketThrowsForOversizedPayload()
		{
			var payload = new byte[SignalShared.MaxPayloadLength + 1];

			Assert.Throws<ArgumentOutOfRangeException>(() => SignalShared.BuildPacket(PacketType.ChatMessage, payload));
		}

		/// <summary>Verifies that a zero-length frame returns a read failure.</summary>
		[Fact]
		public async Task ReadNetworkStreamReturnsFailureForZeroLengthPacket()
		{
			await using var pair = await ConnectedNetworkPair.CreateAsync();
			await pair.ClientStream.WriteAsync(new byte[] { 0, 0 });

			var result = await SignalShared.ReadNetworkStream(pair.ServerStream).WaitAsync(TimeSpan.FromSeconds(2));

			Assert.False(result.Success);
			Assert.Equal(PacketType.Unknown, result.PacketType);
			Assert.Empty(result.Payload);
			Assert.Contains("Invalid packet length", result.ErrorMsg);
		}

		/// <summary>Verifies that a header-only stream packet decodes with an empty payload.</summary>
		[Fact]
		public async Task ReadNetworkStreamReturnsHeaderOnlyPacketWithEmptyPayload()
		{
			await using var pair = await ConnectedNetworkPair.CreateAsync();
			await pair.ClientStream.WriteAsync(SignalShared.BuildHeaderOnlyPacket(PacketType.HeartBeat));

			var result = await SignalShared.ReadNetworkStream(pair.ServerStream).WaitAsync(TimeSpan.FromSeconds(2));

			Assert.True(result.Success);
			Assert.Equal(PacketType.HeartBeat, result.PacketType);
			Assert.InRange(result.SentAtUnixMilliseconds,
				DateTimeOffset.UtcNow.AddSeconds(-5).ToUnixTimeMilliseconds(),
				DateTimeOffset.UtcNow.AddSeconds(1).ToUnixTimeMilliseconds());
			Assert.Empty(result.Payload);
		}

		/// <summary>Verifies that packet framing preserves the supplied timestamp and payload.</summary>
		[Fact]
		public async Task BuildAndReadPacketPreservesExplicitTimestampAndPayload()
		{
			const long timestamp = 1_725_000_123_456;
			byte[] payload = [10, 20, 30];
			await using var stream = new MemoryStream(SignalShared.BuildPacket(PacketType.PlayerInput, payload, timestamp));

			ReadNetworkPacketResult result = await SignalShared.ReadNetworkStream(stream);

			Assert.True(result.Success);
			Assert.Equal(timestamp, result.SentAtUnixMilliseconds);
			Assert.Equal(payload, result.Payload);
		}

		/// <summary>Verifies that an incomplete stream frame returns a read failure.</summary>
		[Fact]
		public async Task ReadNetworkStreamReturnsFailureForIncompletePacketBody()
		{
			await using var pair = await ConnectedNetworkPair.CreateAsync();
			await pair.ClientStream.WriteAsync(new byte[] { 0, SignalShared.HeaderSize + 1, (byte)PacketType.ChatMessage });
			pair.Client.Close();

			var result = await SignalShared.ReadNetworkStream(pair.ServerStream).WaitAsync(TimeSpan.FromSeconds(2));

			Assert.False(result.Success);
			Assert.Equal(PacketType.Unknown, result.PacketType);
			Assert.Empty(result.Payload);
			Assert.Contains("Unable to read packet", result.ErrorMsg);
		}

		private sealed class ConnectedNetworkPair : IAsyncDisposable
		{
			public TcpClient Client { get; }
			public TcpClient Server { get; }
			public NetworkStream ClientStream => Client.GetStream();
			public NetworkStream ServerStream => Server.GetStream();

			private ConnectedNetworkPair(TcpClient client, TcpClient server)
			{
				Client = client;
				Server = server;
			}

			/// <summary>Creates a connected loopback pair for exchanging test packets.</summary>
			public static async Task<ConnectedNetworkPair> CreateAsync()
			{
				var listener = new TcpListener(IPAddress.Loopback, 0);
				listener.Start();
				int port = ((IPEndPoint)listener.LocalEndpoint).Port;

				var client = new TcpClient();
				var connectTask = client.ConnectAsync(IPAddress.Loopback, port);
				var server = await listener.AcceptTcpClientAsync();
				await connectTask;
				listener.Stop();

				return new ConnectedNetworkPair(client, server);
			}

			/// <summary>Closes both ends of the test connection.</summary>
			public ValueTask DisposeAsync()
			{
				Client.Dispose();
				Server.Dispose();
				return ValueTask.CompletedTask;
			}
		}
	}
}
