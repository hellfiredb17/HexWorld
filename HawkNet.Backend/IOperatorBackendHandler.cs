using System.Net.Http;
using System.Text.Json;

namespace HawkNet.Backend;

/// <summary>Describes a credential field that a sign-in method collects and saves.</summary>
public sealed record OperatorBackendField(string JsonName, string Label, bool IsSensitive = false);

/// <summary>Defines the fields, validation, and backend construction for one sign-in method.</summary>
public interface IOperatorBackendHandler
{
    string ProviderId => SignInType.ToString();
    SignInType SignInType { get; }
    string DisplayName { get; }
    IReadOnlyList<OperatorBackendField> Fields { get; }

    /// <summary>Validates saved credentials and returns a factory for independent backend instances.</summary>
    Func<HttpClient, IOperatorBackend> PrepareBackend(JsonElement config);
}

/// <summary>Creates the account adapter corresponding to a configured operator backend instance.</summary>
public interface IAccountProviderFactory : IOperatorBackendHandler
{
    /// <summary>Adapts the configured backend, preserving its session and credential settings.</summary>
    IAccountProvider CreateAccountProvider(IOperatorBackend backend);
}
