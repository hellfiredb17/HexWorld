using HawkNet.Backend;
using HawkNet.Core.UI;

namespace HawkNet.Desktop.UI;

internal sealed class AccountInput(string email, string password)
{
    internal string Email { get; } = email;
    internal string Password { get; } = password;
}

internal sealed class DesktopAccountFlow(Func<(IOperatorBackend Backend, IAccountProvider Accounts)> create)
{
    private Guid? _hostingOwner;

    internal IOperatorBackend? Backend { get; private set; }
    internal IOperatorSession? Session { get; private set; }
    internal string? Notice { get; private set; }
    internal string? Error { get; private set; }

    internal IReadOnlyDictionary<string, ViewActionHandler> Handlers => new Dictionary<string, ViewActionHandler>
    {
        ["Authenticate"] = (input, token) => AuthenticateAsync(input, false, token),
        ["RegisterAccount"] = (input, token) => AuthenticateAsync(input, true, token),
        ["RequestPasswordReset"] = RequestResetAsync
    };

    internal void ClearSession(bool hosting = false)
    {
        if (hosting && Session is IHostedGameSession current)
        {
            _hostingOwner = current.OwnerId;
        }
        else if (!hosting)
        {
            _hostingOwner = null;
        }
        Backend = null;
        Session = null;
    }

    private async Task<ViewActionResult> AuthenticateAsync(object? payload, bool register, CancellationToken token)
    {
        var input = RequireInput(payload);
        var (backend, accounts) = create();
        var result = register
            ? await accounts.RegisterAsync(input.Email, input.Password, token)
            : await accounts.SignInAsync(input.Email, input.Password, token);
        token.ThrowIfCancellationRequested();
        switch (result)
        {
            case AccountResult.Authenticated authenticated:
                if (_hostingOwner is Guid owner &&
                    (authenticated.Session is not IHostedGameSession hosted || hosted.OwnerId != owner))
                {
                    Error = "Sign in with the account that owns the running games.";
                    return new("Rejected");
                }
                _hostingOwner = null;
                Session = authenticated.Session;
                Backend = backend;
                return new("Authenticated");
            case AccountResult.EmailConfirmationRequired when register:
                Notice = "Check your email for a confirmation link, then sign in.";
                return new("EmailConfirmationRequired");
            case AccountResult.Rejected rejected:
                Error = rejected.Message;
                return new("Rejected");
            default:
                throw new InvalidDataException("Unexpected authentication result.");
        }
    }

    private async Task<ViewActionResult> RequestResetAsync(object? payload, CancellationToken token)
    {
        var input = RequireInput(payload);
        var result = await create().Accounts.RequestPasswordResetAsync(input.Email, token);
        token.ThrowIfCancellationRequested();
        if (result is RecoveryRequestResult.Rejected rejected)
        {
            Error = rejected.Message;
            return new("Rejected");
        }

        if (result is not RecoveryRequestResult.Accepted)
        {
            throw new InvalidDataException("Unexpected recovery result.");
        }

        Notice = "If there’s an account for this email, you’ll receive a password reset link.";
        return new("Accepted");
    }

    private AccountInput RequireInput(object? payload)
    {
        Notice = null;
        Error = null;
        return payload as AccountInput ?? throw new ArgumentException("Account input is required.");
    }
}
