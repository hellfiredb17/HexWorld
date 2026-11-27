/*
 * Owner: Duncan Budinger
 * Project: HawkNet
 */

using HawkNet.Core.Shared;

namespace HawkNet.Core.Client
{
	/// <summary>Identifies the local player and the initial game state received during connection.</summary>
	public readonly record struct ClientConnectedEvent(
		int PlayerId,
		string GameStateId,
		byte[] GameStatePayload) : IGameEvent;

	/// <summary>Carries the restored player identity and state received on reconnect.</summary>
	public readonly record struct ClientReconnectedEvent(
		int PlayerId,
		string GameStateId,
		byte[] GameStatePayload) : IGameEvent;

	public readonly record struct ClientDisconnectedEvent : IGameEvent;

	/// <summary>Carries the packet type and raw payload received from the server.</summary>
	public readonly record struct ClientPacketReceivedEvent(
		PacketType PacketType,
		byte[] Payload) : IGameEvent;

	/// <summary>Carries one chat entry received by the client.</summary>
	public readonly record struct ClientChatMessageReceivedEvent(ChatEntry Entry) : IGameEvent;

	/// <summary>Carries the replacement chat history received by the client.</summary>
	public readonly record struct ClientChatHistoryReceivedEvent(IReadOnlyList<ChatEntry> History) : IGameEvent;

	/// <summary>Identifies the local player and their updated display name.</summary>
	public readonly record struct ClientDisplayNameChangedEvent(int PlayerId, string DisplayName) : IGameEvent;

	/// <summary>Carries the server's target game state and its entry payload.</summary>
	public readonly record struct ClientGameStateChangeReceivedEvent(
		string GameStateId,
		byte[] GameStatePayload) : IGameEvent;

	/// <summary>Carries the lobby readiness update received from the server.</summary>
	public readonly record struct ClientChatLobbyReadyStateReceivedEvent(
		ChatLobbyReadyStateResponse ReadyState) : IGameEvent;

	/// <summary>Carries the current lobby countdown received from the server.</summary>
	public readonly record struct ClientChatLobbyCountdownReceivedEvent(
		ChatLobbyCountdownResponse Countdown) : IGameEvent;

	/// <summary>Carries a lobby roster update received from the server.</summary>
	public readonly record struct ClientChatLobbyPlayerStateReceivedEvent(
		ChatLobbyPlayerStateResponse PlayerState) : IGameEvent;

	/// <summary>Carries the server's match phase update.</summary>
	public readonly record struct ClientMatchPhaseChangeReceivedEvent(
		MatchPhaseChangeResponse PhaseChange) : IGameEvent;

	/// <summary>Identifies a game-specific message and its payload.</summary>
	public readonly record struct ClientGameStateMessageReceivedEvent(
		string MessageId,
		byte[] Payload) : IGameEvent;

	/// <summary>Describes the protocol or module mismatch that prevented the client from connecting.</summary>
	public readonly record struct ClientCompatibilityFailedEvent(
		ClientCompatibilityFailureReason Reason,
		string Message,
		string? ModuleId,
		string? DependencyId,
		string? RequestedVersion,
		string? SupportedVersion,
		ClientRuntimeManifest Manifest) : IGameEvent;

	/// <summary>Reports the reason a client handshake failed and the associated exception if available.</summary>
	public readonly record struct ClientHandshakeFailedEvent(string Message, Exception? Exception) : IGameEvent;

	/// <summary>Identifies the failed client state transition and its cause.</summary>
	public readonly record struct ClientStateEntryFailedEvent(
		string GameStateId,
		string Message,
		Exception? Exception) : IGameEvent;

	/// <summary>Reports a client fault with its message and optional exception.</summary>
	public readonly record struct ClientFaultedEvent(string Message, Exception? Exception) : IGameEvent;
}
