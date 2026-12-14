using HawkNet.Backend;

namespace HawkNet.Desktop.UI;

/// <summary>Preserves the directory view's legacy injected operator backend constructor.</summary>
internal sealed class LegacyAccountProvider(IOperatorBackend backend) : AccountProvider
{
    /// <inheritdoc/>
    public override async Task<AccountResult> SignInAsync(string email, string password, CancellationToken token)
    {
        return new AccountResult.Authenticated(await backend.SignInAsync(email, password, token));
    }

    /// <inheritdoc/>
    public override async Task<AccountResult> RegisterAsync(string email, string password, CancellationToken token)
    {
        var session = await backend.RegisterAsync(email, password, token);
        return session == null ? new AccountResult.EmailConfirmationRequired() : new AccountResult.Authenticated(session);
    }

    /// <inheritdoc/>
    public override Task<RecoveryRequestResult> RequestPasswordResetAsync(string email, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return Task.FromResult<RecoveryRequestResult>(new RecoveryRequestResult.Rejected("This backend does not support password recovery."));
    }
}
