using System.Text.Json;

namespace HawkNet.Backend;

public interface IOperatorBackend
{
	/// <summary>Authenticates the operator with their email and password and returns a session.</summary>
	Task<IOperatorSession> SignInAsync(string email, string password, CancellationToken token);

	/// <summary>Creates an operator account and returns a session if the operator can sign in immediately.</summary>
	/// <returns>A session, or null when the operator must confirm their email before signing in.</returns>
	Task<IOperatorSession?> RegisterAsync(string emqail, string password, CancellationToken token);

	/// <summary>Adds an open game to the signed-in operator's directory and reports any failure.</summary>
	Task<ResponseStatus> RegisterInstanceAsync(string worldId, string serverName, string host, int port, string transport, int maxPlayers, CancellationToken token);

	/// <summary>Removes the matching game from the signed-in operator's directory and reports any failure.</summary>
	Task<ResponseStatus> UnregisterInstanceAsync(string worldId, string serverName, string host, int port, string transport, CancellationToken token);

	/// <summary>Refreshes this running instance's heartbeat and occupied slot count.</summary>
	Task<ResponseStatus> HeartbeatInstanceAsync(GameInstanceKey instance, int currentPlayers, CancellationToken token);
}

public interface IOperatorSession
{
	/// <summary>Returns the running instances visible to this operator or throws if sign-in is required.</summary>
	Task<IReadOnlyList<RunningInstance>> ListRunningInstancesAsync(CancellationToken token);
	/// <summary>Signs the operator out of this session.</summary>
	Task SignOutAsync(CancellationToken token);
}

/// <summary>Describes a running server's endpoint, world, and player capacity in the operator directory.</summary>
public sealed record RunningInstance(Guid Id, string WorldId, string ServerName, string Host,
	int Port, string Transport, int CurrentPlayers, int MaxPlayers);

/// <summary>Identifies one advertised game within its operator's directory.</summary>
public sealed record GameInstanceKey(string WorldId, string ServerName, string Host, int Port, string Transport);

/// <summary>Indicates that the operator must sign in again to continue.</summary>
public sealed class OperatorSignInRequiredException() : Exception("Your session has ended. Sign in again.");
