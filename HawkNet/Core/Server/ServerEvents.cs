/*
 * Owner: Duncan Budinger
 * Project: HawkNet
 */

using HawkNet.Core.Shared;

namespace HawkNet.Core.Server
{
	public enum ConnectionCloseReason
	{
		Unknown,
		ClientDisconnected,
		ServerShutdown,
		HeartbeatTimeout,
		SessionTimeout,
		InvalidReconnectPayload,
		InvalidReconnectToken,
		MaxPlayersReached,
		MaxConcurrentConnectionsReached,
		RemoteIpNotAllowed,
		TooManyInvalidPackets,
		PacketRateLimitExceeded,
		HandshakeTimeout,
		ServerInboxFull,
		OutboundQueueFull,
		SendFailed,
		ProtocolError,
		ReliableDeliveryFailed
	}

	/// <summary>Identifies a player whose connection has been established.</summary>
	public readonly record struct PlayerConnectedEvent(int PlayerId) : IGameEvent;
	/// <summary>Identifies a player who has resumed an existing session.</summary>
	public readonly record struct PlayerReconnectedEvent(int PlayerId) : IGameEvent;
	/// <summary>Identifies the player and the reason their connection was lost.</summary>
	public readonly record struct PlayerConnectionLostEvent(int PlayerId, ConnectionCloseReason Reason) : IGameEvent;
	/// <summary>Identifies the disconnected player and the reason for disconnection.</summary>
	public readonly record struct PlayerDisconnectedEvent(int PlayerId, ConnectionCloseReason Reason) : IGameEvent;
	/// <summary>Carries the sending player's proposed display name as a packet payload.</summary>
	public readonly record struct DisplayNameUpdateReceivedEvent(int PlayerId, byte[] Payload) : IGameEvent;
	/// <summary>Carries the updated player identity after a display-name change.</summary>
	public readonly record struct PlayerDisplayNameChangedEvent(PlayerIdentity Identity) : IGameEvent;
	/// <summary>Carries a player's input payload to server event handlers.</summary>
	public readonly record struct PlayerInputReceivedEvent(int PlayerId, byte[] Payload) : IGameEvent;
	/// <summary>Carries incoming chat bytes and the sending player's ID.</summary>
	public readonly record struct ChatMessageReceivedEvent(int PlayerId, byte[] Payload) : IGameEvent;
	/// <summary>Carries a chat entry accepted into the server's history.</summary>
	public readonly record struct ChatMessageLoggedEvent(ChatEntry Entry) : IGameEvent;
	/// <summary>Carries the player's lobby readiness request payload.</summary>
	public readonly record struct ChatLobbyReadyRequestReceivedEvent(int PlayerId, byte[] Payload) : IGameEvent;
	/// <summary>Identifies the requesting player, match command, and command payload.</summary>
	public readonly record struct MatchCommandReceivedEvent(int PlayerId, string CommandId, byte[] Payload) : IGameEvent;
	/// <summary>Identifies a rejected match command and the reason for rejection.</summary>
	public readonly record struct MatchCommandRejectedEvent(int PlayerId, string CommandId, string Reason) : IGameEvent;
	/// <summary>Carries a game-specific message from a player to the active state.</summary>
	public readonly record struct GameStateMessageReceivedEvent(int PlayerId, string MessageId, byte[] Payload) : IGameEvent;
	/// <summary>Describes the new match phase and its state payload.</summary>
	public readonly record struct MatchPhaseChangedEvent(string PhaseId, MatchPhaseSettings Phase, MatchPayload Payload) : IGameEvent;
	/// <summary>Identifies the player who joined the match.</summary>
	public readonly record struct MatchPlayerJoinedEvent(MatchPlayer Player) : IGameEvent;
	/// <summary>Identifies the match player and the reason their connection closed.</summary>
	public readonly record struct MatchPlayerDisconnectedEvent(MatchPlayer Player, ConnectionCloseReason Reason) : IGameEvent;
	/// <summary>Carries the match state at startup.</summary>
	public readonly record struct MatchStartedEvent(MatchPayload Payload) : IGameEvent;
	/// <summary>Carries the match state at completion.</summary>
	public readonly record struct MatchEndedEvent(MatchPayload Payload) : IGameEvent;
	/// <summary>Signals natural completion of the final configured match phase.</summary>
	public readonly record struct MatchCompletedEvent : IGameEvent;
	/// <summary>Requests entry to a named game state with the supplied payload.</summary>
	public readonly record struct GameStateTransitionRequestedEvent(string ToStateId, byte[] Payload) : IGameEvent;
	/// <summary>Identifies the previous and current states of a completed transition.</summary>
	public readonly record struct GameStateTransitionCompletedEvent(string FromStateId, string ToStateId) : IGameEvent;
	/// <summary>Reports the attempted state transition and its failure reason.</summary>
	public readonly record struct GameStateTransitionFailedEvent(string ToStateId, string? FromStateId, string Reason) : IGameEvent;
	/// <summary>Requests packet delivery to one player with an optional delivery policy.</summary>
	public readonly record struct SendPlayerMessageEvent(int PlayerId, PacketType PacketType, byte[] Payload, DeliveryOptions? Delivery = null) : IGameEvent;
	/// <summary>Requests packet delivery to connected players with an optional delivery policy.</summary>
	public readonly record struct BroadcastMessageEvent(PacketType PacketType, byte[] Payload, DeliveryOptions? Delivery = null) : IGameEvent;
}
