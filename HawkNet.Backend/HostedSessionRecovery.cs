namespace HawkNet.Backend;

/// <summary>Indicates when automatic token refresh can no longer renew an operator session.</summary>
public interface IOperatorSessionHealth
{
    bool RequiresSignIn { get; }
}

/// <summary>Keeps a managed host bound to the original operator across credential renewal.</summary>
public sealed class HostedSessionRecovery(IHostedGameSession initial, Func<CancellationToken, Task<IOperatorSession>> signIn)
{
    private IHostedGameSession _current = initial;

    public IHostedGameSession Current => Volatile.Read(ref _current);

    /// <summary>Attempts one replacement after invalidation. The host controls the retry cadence.</summary>
    public async Task RenewIfRequiredAsync(CancellationToken token)
    {
        if (Current is not IOperatorSessionHealth { RequiresSignIn: true })
        {
            return;
        }
        token.ThrowIfCancellationRequested();
        var candidate = await signIn(token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (candidate is not IHostedGameSession replacement || replacement.OwnerId == Guid.Empty ||
            replacement.OwnerId != Current.OwnerId)
        {
            throw new OperatorSignInRequiredException();
        }
        Volatile.Write(ref _current, replacement);
    }
}
