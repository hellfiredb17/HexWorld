namespace HawkNet.Backend;

public interface IGameRegistrationSession
{
    /// <summary>Confirms accepted players with redeemed tickets and returns the unique registered count.</summary>
    Task<int> RegisterPlayersAsync(Guid instanceId, Guid[] players, CancellationToken token);
}

public interface IGameCapacitySession
{
    /// <summary>Reports connected players and every account holding a live or reserved slot.</summary>
    Task<ResponseStatus> PublishCapacityAsync(Guid id, GameInstanceKey key, int connected, Guid[] accounts, CancellationToken token);
}

/// <summary>Publishes hosted games using a stable instance identity and the authenticated owner's credentials.</summary>
public interface IHostedGameSession : IOperatorSession
{
    Guid OwnerId { get; }

    /// <summary>Registers the ready game under its stable identity.</summary>
    Task<ResponseStatus> RegisterAsync(Guid instanceId, GameInstanceKey key, int capacity, CancellationToken token);

    /// <summary>Updates the occupied slots and heartbeat of the selected game.</summary>
    Task<ResponseStatus> HeartbeatAsync(Guid instanceId, GameInstanceKey key, int players, CancellationToken token);

    /// <summary>Closes the selected registration using both its identity and endpoint.</summary>
    Task<ResponseStatus> UnregisterAsync(Guid instanceId, GameInstanceKey key, CancellationToken token);
}
