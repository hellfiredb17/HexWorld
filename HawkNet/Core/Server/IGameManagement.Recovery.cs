namespace HawkNet.Core.Server;

public sealed record InterruptedGame(Guid Id, string ServerName, DateTimeOffset? SavedAt, string? Warning = null)
{
    public bool CanRecover => SavedAt.HasValue;
}

public partial interface IGameManagement
{
    /// <summary>Captures the signed-in owner's active game immediately.</summary>
    Task SaveAsync(Guid instanceId, CancellationToken token = default);

    /// <summary>Permanently removes both snapshots of an interrupted game after owner confirmation.</summary>
    Task DiscardAsync(Guid instanceId, CancellationToken token = default);

    /// <summary>Lists interrupted games belonging to the signed-in operator.</summary>
    Task<IReadOnlyList<InterruptedGame>> ListInterruptedAsync(CancellationToken token = default);

    /// <summary>Restores the selected game and publishes its ready endpoint.</summary>
    Task RecoverAsync(Guid instanceId, CancellationToken token = default);
}
