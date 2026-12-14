namespace HawkNet.Backend.Supabase;

internal sealed class SupabaseAccountRejectedException(string message) : InvalidOperationException(message);

/// <summary>Maps Supabase email account operations to HawkNet outcomes.</summary>
public sealed class SupabaseAccountProvider(OperatorUrlAndKeyBackend backend) : AccountProvider
{
    /// <inheritdoc/>
    public override async Task<AccountResult> SignInAsync(string email, string password, CancellationToken token)
    {
        try
        {
            var session = await backend.SignInAsync(email, password, token);
            return new AccountResult.Authenticated(session);
        }
        catch (SupabaseAccountRejectedException rejected)
        {
            return new AccountResult.Rejected(rejected.Message);
        }
    }

    /// <inheritdoc/>
    public override async Task<AccountResult> RegisterAsync(string email, string password, CancellationToken token)
    {
        try
        {
            var session = await backend.RegisterAsync(email, password, token);
            return session is null
                ? new AccountResult.EmailConfirmationRequired()
                : new AccountResult.Authenticated(session);
        }
        catch (SupabaseAccountRejectedException rejected)
        {
            return new AccountResult.Rejected(rejected.Message);
        }
    }

    /// <inheritdoc/>
    public override Task<RecoveryRequestResult> RequestPasswordResetAsync(string email, CancellationToken token)
    {
        return backend.RequestRecoveryEmailAsync(email, token);
    }
}
