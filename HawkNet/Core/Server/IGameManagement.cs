namespace HawkNet.Core.Server;

/// <summary>Reports the most recent directory publication outcome for a managed game.</summary>
public enum GamePublicationStatus
{
    Published,
    Delayed,
    Failed,
    AuthenticationRequired,
    CleanupPending
}

/// <summary>Lists installed world files and the server profile defaults for new games.</summary>
public sealed record GameCreationOptions(IReadOnlyList<string> Worlds, string DefaultWorld, int MaxPlayers);

/// <summary>Specifies a game's world, capacity and automatic save interval.</summary>
public sealed record GameCreationSettings(string ServerName, string World, int MaxPlayers, int SnapshotIntervalSeconds = 60);

/// <summary>Describes local capacity and the most recent backend registration count, if available.</summary>
public sealed record GameCapacity(int Connections, int MaxConnections, int ActivePlayers, int MaxPlayers,
    int ReservedSlots, int WaitingPlayers, int? RegisteredPlayers, int TotalSpawns, int OpenSpawns, int OpenNearby);

/// <summary>Describes an owned local game, including a stopped host awaiting directory cleanup.</summary>
public sealed record LocalGame(Guid Id, string WorldId, string ServerName, string Host, int Port,
    string Transport, int CurrentPlayers, int MaxPlayers, bool CleanupPending,
    DateTimeOffset? LastSavedAt = null, string? SaveError = null,
    TimeSpan Runtime = default, GameHostLifecycleState Lifecycle = GameHostLifecycleState.Running)
{
    public GamePublicationStatus Publication { get; init; } = GamePublicationStatus.Published;
    public GameCapacity? Capacity { get; init; }
}

/// <summary>Manages independent games hosted by the signed-in operator.</summary>
public partial interface IGameManagement
{
    /// <summary>Returns the choices available when opening the creation form.</summary>
    GameCreationOptions GetCreationOptions();

    /// <summary>Validates the selected world and starts an independent game.</summary>
    Task<Guid> CreateAsync(GameCreationSettings settings, CancellationToken token = default);

    /// <summary>Lists this owner's local hosts without querying the remote directory.</summary>
    Task<IReadOnlyList<LocalGame>> ListLocalAsync(CancellationToken token = default);

    /// <summary>Indicates whether this process currently hosts games.</summary>
    bool HasRunningGames { get; }

    /// <summary>Loads and publishes a new game and returns its stable directory identity.</summary>
    Task<Guid> CreateAsync(string serverName, int snapshotIntervalSeconds = 60, CancellationToken token = default);

    /// <summary>Stops all locally hosted games and closes their directory registrations.</summary>
    Task ShutdownAsync();
}
