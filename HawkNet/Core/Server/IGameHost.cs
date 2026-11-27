/*
 * Owner: Duncan Budinger
 * Project: HawkNet
 * Created: 10/30/2025 10:56:52 PM
 * Description: Game host interface.
 */

namespace HawkNet.Core.Server
{
	public interface IGameHost
	{
		/// <summary>Starts the host's game state, transport, and simulation loop.</summary>
		public Task BeginAsync();
		/// <summary>Stops the simulation and releases the host's active connections and services.</summary>
		public Task StopAsync();

	} // end class
} // end namespace
