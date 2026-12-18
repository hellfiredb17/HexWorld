namespace HawkNet.Backend;

/// <summary>A player's renewable identity, independent of operator hosting and individual game tickets.</summary>
public interface IPlayerSession : IJoinableGameDirectory, IDisposable
{
    string? Email { get; }

    /// <summary>Authenticates once until sign-out or rejected renewal.</summary>
    Task SignInAsync(string email, string password, CancellationToken token);

    /// <summary>Requests a fresh single-use ticket for this player.</summary>
    Task<Guid> IssueGameTicketAsync(Guid instanceId, CancellationToken token);

    /// <summary>Ends the current player session and clears the local identity.</summary>
    Task SignOutAsync(CancellationToken token);
}

public sealed class PlayerAccountSession : IPlayerSession
{
    private readonly Func<string, string, CancellationToken, Task<IOperatorSession>> _authenticate;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly CancellationTokenSource _lifetime = new();
    private IOperatorSession? _session;

    public string? Email { get; private set; }

    /// <summary>Uses a dedicated player authentication provider for this client's lifetime.</summary>
    public PlayerAccountSession(Func<string, string, CancellationToken, Task<IOperatorSession>> authenticate)
    {
        _authenticate = authenticate;
    }

    /// <summary>Authenticates the player without retaining their password.</summary>
    public async Task SignInAsync(string email, string password, CancellationToken token)
    {
        await RunAsync(async ct =>
        {
            if (_session != null)
            {
                if (!string.Equals(email, Email, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("Sign out before changing players.");
                }
                return true;
            }
            var session = await _authenticate(email, password, ct).ConfigureAwait(false);
            if (session is not IJoinableGameDirectory || session is not IGameTicketSession)
            {
                throw new InvalidOperationException("This backend does not support authenticated game discovery and joining.");
            }
            ct.ThrowIfCancellationRequested();
            _session = session;
            Email = email;
            return true;
        }, token).ConfigureAwait(false);
    }

    /// <summary>Lists open games and this player's reserved slots using the renewable session.</summary>
    public Task<IReadOnlyList<JoinableGame>> ListJoinableGamesAsync(CancellationToken token) =>
        RunAsync(ct => ((IJoinableGameDirectory)RequireSession()).ListJoinableGamesAsync(ct), token);

    /// <summary>Requests a new ticket without repeating password authentication.</summary>
    public Task<Guid> IssueGameTicketAsync(Guid instanceId, CancellationToken token) =>
        RunAsync(ct => ((IGameTicketSession)RequireSession()).IssueGameTicketAsync(instanceId, ct), token);

    /// <summary>Clears local credentials even if the backend cannot complete sign-out.</summary>
    public Task SignOutAsync(CancellationToken token) =>
        RunAsync(async ct =>
        {
            var session = _session;
            Clear();
            if (session != null)
            {
                await session.SignOutAsync(ct).ConfigureAwait(false);
            }
            return true;
        }, token);

    /// <summary>Cancels pending work and releases the player identity.</summary>
    public void Dispose()
    {
        _lifetime.Cancel();
        Clear();
    }

    private IOperatorSession RequireSession() => _session ?? throw new OperatorSignInRequiredException();

    private void Clear()
    {
        _session = null;
        Email = null;
    }

    private async Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> run, CancellationToken token)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, _lifetime.Token);
        await _gate.WaitAsync(linked.Token).ConfigureAwait(false);
        try
        {
            var result = await run(linked.Token).ConfigureAwait(false);
            linked.Token.ThrowIfCancellationRequested();
            return result;
        }
        catch (OperatorSignInRequiredException)
        {
            Clear();
            throw;
        }
        finally
        {
            if (_lifetime.IsCancellationRequested)
            {
                Clear();
            }
            _gate.Release();
        }
    }
}
