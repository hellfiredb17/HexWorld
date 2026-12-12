namespace HawkNet.Backend;

/// <summary>Provider-neutral account operations. Cancellation and infrastructure failures propagate to the caller.</summary>
public interface IAccountProvider
{
    /// <summary>Returns an authenticated session or a user-facing rejection.</summary>
    Task<AccountResult> SignInAsync(string email, string password, CancellationToken token);

    /// <summary>Returns a session, an email-confirmation requirement, or a rejection.</summary>
    Task<AccountResult> RegisterAsync(string email, string password, CancellationToken token);

    /// <summary>Requests a browser recovery email. Acceptance must not disclose whether the address exists.</summary>
    Task<RecoveryRequestResult> RequestPasswordResetAsync(string email, CancellationToken token);
}

/// <summary>Base contract for an installed provider's account adapter.</summary>
public abstract class AccountProvider : IAccountProvider
{
    /// <inheritdoc/>
    public abstract Task<AccountResult> SignInAsync(string email, string password, CancellationToken token);

    /// <inheritdoc/>
    public abstract Task<AccountResult> RegisterAsync(string email, string password, CancellationToken token);

    /// <inheritdoc/>
    public abstract Task<RecoveryRequestResult> RequestPasswordResetAsync(string email, CancellationToken token);
}

/// <summary>The application outcome of an authentication or registration attempt.</summary>
public abstract record AccountResult
{
    private AccountResult() { }

    public sealed record Authenticated(IOperatorSession Session) : AccountResult;
    public sealed record EmailConfirmationRequired : AccountResult;
    public sealed record Rejected(string Message) : AccountResult;
}

/// <summary>The outcome of requesting recovery. Completion takes place in the provider's portal.</summary>
public abstract record RecoveryRequestResult
{
    private RecoveryRequestResult() { }

    public sealed record Accepted : RecoveryRequestResult;
    public sealed record Rejected(string Message) : RecoveryRequestResult;
}
