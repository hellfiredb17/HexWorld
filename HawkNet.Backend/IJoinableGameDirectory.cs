namespace HawkNet.Backend;

public sealed record JoinableGame(Guid Id, string ServerName, string Host, int Port, string Transport);

public interface IJoinableGameDirectory
{
    /// <summary>Lists live games with available slots across owners and returns their advertised endpoints.</summary>
    Task<IReadOnlyList<JoinableGame>> ListJoinableGamesAsync(CancellationToken token);
}
