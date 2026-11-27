namespace HawkNet.Backend;

public interface IOperatorBackend
{
    Task<IOperatorSession> SignInAsync(string email, string password, CancellationToken token);
    /// <returns>A session, or null when the operator must confirm their email before signing in.</returns>
    Task<IOperatorSession?> RegisterAsync(string email, string password, CancellationToken token);
}

public interface IOperatorSession
{
    Task<IReadOnlyList<RunningInstance>> ListRunningInstancesAsync(CancellationToken token);
    Task SignOutAsync(CancellationToken token);
}

public sealed record RunningInstance(Guid Id, string WorldId, string ServerName, string Host,
    int Port, string Transport, int CurrentPlayers, int MaxPlayers);

public sealed class OperatorSignInRequiredException() : Exception("Your session has ended. Sign in again.");
