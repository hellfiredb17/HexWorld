/*
 * Owner: Duncan Budinger
 * Project: HawkNet
 * Created: 10/31/2025 12:29:50 AM
 * Description: Interface for game state representation.
 */

using HawkNet.Core.Server;

namespace HawkNet.Core.Shared
{
	public interface IGameState : IDisposable
	{		
		/// <summary>Activates the state with the supplied entry payload.</summary>
		public void Enter(byte[] transitionPayload);
		/// <summary>Advances the active state by the elapsed time for this tick.</summary>
		public void Update(float deltaTime);
		/// <summary>Leaves the current state and releases its active state data.</summary>
		public void Exit();		

		/// <summary>Requests packet delivery to the specified player.</summary>
		public Task SendMessageAsync(int id, PacketType packetType, byte[] payload, CancellationToken token = default);
		/// <summary>Requests packet delivery to the specified player.</summary>
		public Task SendMessageAsync(int id, PacketType packetType, byte[] payload, DeliveryOptions delivery, CancellationToken token = default) =>
			SendMessageAsync(id, packetType, payload, token);
		/// <summary>Requests delivery of the packet to all connected players.</summary>
		public Task BroadcastAsync(PacketType packetType, byte[] payload, CancellationToken token = default);
		/// <summary>Requests delivery of the packet to all connected players.</summary>
		public Task BroadcastAsync(PacketType packetType, byte[] payload, DeliveryOptions delivery, CancellationToken token = default) =>
			BroadcastAsync(packetType, payload, token);

	} // end class

	public interface IAsyncGameState : IGameState
	{
		/// <summary>Activates the state with the supplied transition payload.</summary>
		Task EnterAsync(byte[] transitionPayload, CancellationToken token = default);
		/// <summary>Advances the state by the elapsed time for this tick.</summary>
		Task TickAsync(float deltaTime, CancellationToken token = default);
		/// <summary>Leaves the active state.</summary>
		Task ExitAsync(CancellationToken token = default);
	}
} // end namespace
