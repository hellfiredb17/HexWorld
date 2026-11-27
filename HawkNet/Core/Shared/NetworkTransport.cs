using System.Net;
using System.Net.Sockets;

namespace HawkNet.Core.Shared
{
	public interface ITransportConnection : IAsyncDisposable
	{
		bool IsConnected { get; }
		EndPoint? RemoteEndPoint { get; }

		/// <summary>Sends a framed packet over the connection.</summary>
		Task SendAsync(byte[] packet, CancellationToken token = default);
		/// <summary>Sends a framed packet over the connection.</summary>
		Task SendAsync(byte[] packet, DeliveryOptions delivery, CancellationToken token = default) => SendAsync(packet, token);
		/// <summary>Reads the next framed packet and returns its read result.</summary>
		Task<ReadNetworkPacketResult> ReadPacketAsync(CancellationToken token = default);
		/// <summary>Closes the current connection.</summary>
		Task DisconnectAsync();
	}

	public sealed class TcpTransportConnection : ITransportConnection
	{
		private readonly TcpClient _client;
		private readonly NetworkStream _stream;

		/// <summary>Wraps a connected TCP client and its network stream.</summary>
		public TcpTransportConnection(TcpClient client)
		{
			_client = client ?? throw new ArgumentNullException(nameof(client));
			_stream = _client.GetStream();
		}

		public bool IsConnected => _client.Connected;
		public EndPoint? RemoteEndPoint => _client.Client.RemoteEndPoint;

		/// <summary>Sends a framed packet over the connection.</summary>
		public Task SendAsync(byte[] packet, CancellationToken token = default)
		{
			return _stream.WriteAsync(packet, token).AsTask();
		}

		/// <summary>Sends a framed packet over the connection.</summary>
		public Task SendAsync(byte[] packet, DeliveryOptions delivery, CancellationToken token = default) => SendAsync(packet, token);

		/// <summary>Reads the next framed packet and returns its read result.</summary>
		public Task<ReadNetworkPacketResult> ReadPacketAsync(CancellationToken token = default)
		{
			return SignalShared.ReadNetworkStream(_stream, token);
		}

		/// <summary>Closes the current connection.</summary>
		public Task DisconnectAsync()
		{
			_stream.Close();
			_client.Close();
			return Task.CompletedTask;
		}

		/// <summary>Closes the network stream and its TCP client.</summary>
		public ValueTask DisposeAsync()
		{
			_stream.Dispose();
			_client.Dispose();
			return default;
		}
	}
}
