using System.Text.Json;

namespace HawkNet.Backend.Supabase;

internal sealed class UrlAndKeyBackendHandler : IAccountProviderFactory
{
    public string ProviderId => "supabase";
    public SignInType SignInType => SignInType.UrlAndKey;
    public string DisplayName => "URL and key";

    public IReadOnlyList<OperatorBackendField> Fields { get; } =
    [
        new("projectUrl", "Project URL"),
        new("publishableKey", "Publishable key", IsSensitive: true)
    ];

    /// <summary>Shares the configured Supabase backend and its authenticated session with the account adapter.</summary>
    public IAccountProvider CreateAccountProvider(IOperatorBackend backend)
    {
        return new SupabaseAccountProvider((OperatorUrlAndKeyBackend)backend);
    }

    /// <summary>Validates the project URL and key and prepares a Supabase backend factory.</summary>
    public Func<HttpClient, IOperatorBackend> PrepareBackend(JsonElement config)
    {
        if (!config.TryGetProperty("projectUrl", out var url)
            || url.ValueKind != JsonValueKind.String
            || !Uri.TryCreate(url.GetString(), UriKind.Absolute, out var projectUrl))
        {
            throw new InvalidDataException("Enter an absolute project URL.");
        }

        if (!config.TryGetProperty("publishableKey", out var key)
            || key.ValueKind != JsonValueKind.String
            || string.IsNullOrWhiteSpace(key.GetString()))
        {
            throw new InvalidDataException("Enter a publishable key.");
        }

        string publishableKey = key.GetString()!;
        OperatorUrlAndKeyBackend.ValidateSettings(projectUrl, publishableKey);
        return client => new OperatorUrlAndKeyBackend(client, projectUrl, publishableKey);
    }
}
