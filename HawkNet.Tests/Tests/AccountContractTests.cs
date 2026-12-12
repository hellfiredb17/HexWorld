using System.Text.Json;
using HawkNet.Backend;
using HawkNet.Backend.Supabase;
using Xunit;

namespace HawkNet.Tests;

public sealed class AccountContractTests
{
    /// <summary>Loads two adapters with identical credential formats and exercises their shared account contract.</summary>
    [Fact]
    public async Task ConfigurationSelectsInstalledAccountAdapters()
    {
        using var files = new TemporaryConfigDirectory();
        string path = Path.Combine(files.Path, "operator.json");
        var providers = new[] { new Factory("first"), new Factory("second") };
        foreach (var selected in providers)
        {
            using var writer = new Operator(providers);
            var saved = await writer.SaveBackendAsync(path, selected.ProviderId, "My backend", new Dictionary<string, string>());
            Assert.True(saved.Success, saved.ErrorMessage);
            using var reader = new Operator(providers);
            Assert.True((await reader.ConfigureFromFileAsync(path)).Success);
            Assert.Equal(selected.ProviderId, reader.ConfiguredProviderId);
            IAccountProvider account = reader.CreateAccountProvider();
            Assert.Same(selected.Adapter, account);
            Assert.IsType<AccountResult.Authenticated>(await account.SignInAsync("player@example.test", "valid", default));
            Assert.IsType<AccountResult.Rejected>(await account.SignInAsync("player@example.test", "invalid", default));
            Assert.IsType<AccountResult.EmailConfirmationRequired>(await account.RegisterAsync("player@example.test", "valid", default));
            Assert.IsType<RecoveryRequestResult.Accepted>(await account.RequestPasswordResetAsync("unknown@example.test", default));
        }
    }

    /// <summary>Verifies old settings identify Supabase even with a custom provider display name.</summary>
    [Fact]
    public async Task LegacyConfigSelectsSupabaseAndUnknownIdsAreRejected()
    {
        using var files = new TemporaryConfigDirectory();
        string path = Path.Combine(files.Path, "operator.json");
        string backendPath = Path.Combine(files.Path, "backend.json");
        await File.WriteAllTextAsync(path, """{"operatorBackendPath":"backend.json"}""");
        var config = new Dictionary<string, string>
        {
            ["signin"] = "UrlAndKey", ["provider"] = "My backend",
            ["projectUrl"] = "https://example.test", ["publishableKey"] = "sb_publishable_test"
        };
        await File.WriteAllTextAsync(backendPath, JsonSerializer.Serialize(config));
        using var client = new Operator();
        Assert.True((await client.ConfigureFromFileAsync(path)).Success);
        Assert.IsType<OperatorUrlAndKeyBackend>(client.CreateBackend());
        config["providerId"] = "missing";
        await File.WriteAllTextAsync(backendPath, JsonSerializer.Serialize(config));
        Assert.False((await client.ConfigureFromFileAsync(path)).Success);
    }

    private sealed class Factory(string id) : IAccountProviderFactory
    {
        public string ProviderId => id;
        public SignInType SignInType => SignInType.UrlAndKey;
        public string DisplayName => id;
        public IReadOnlyList<OperatorBackendField> Fields => [];
        public TestAdapter Adapter { get; } = new();

        /// <inheritdoc/>
        public Func<HttpClient, IOperatorBackend> PrepareBackend(JsonElement config)
        {
            return client => new OperatorUrlAndKeyBackend(client, new Uri("https://example.test"), "sb_publishable_test");
        }

        /// <inheritdoc/>
        public IAccountProvider CreateAccountProvider(IOperatorBackend backend) => Adapter;
    }

    private sealed class TestAdapter : AccountProvider, IOperatorSession
    {
        /// <inheritdoc/>
        public override Task<AccountResult> SignInAsync(string email, string password, CancellationToken token)
        {
            return Task.FromResult<AccountResult>(password == "valid"
                ? new AccountResult.Authenticated(this) : new AccountResult.Rejected("Invalid credentials."));
        }

        /// <inheritdoc/>
        public override Task<AccountResult> RegisterAsync(string email, string password, CancellationToken token)
        {
            return Task.FromResult<AccountResult>(new AccountResult.EmailConfirmationRequired());
        }

        /// <inheritdoc/>
        public override Task<RecoveryRequestResult> RequestPasswordResetAsync(string email, CancellationToken token)
        {
            return Task.FromResult<RecoveryRequestResult>(new RecoveryRequestResult.Accepted());
        }

        /// <inheritdoc/>
        public Task<IReadOnlyList<RunningInstance>> ListRunningInstancesAsync(CancellationToken token) =>
            Task.FromResult<IReadOnlyList<RunningInstance>>([]);

        /// <inheritdoc/>
        public Task SignOutAsync(CancellationToken token) => Task.CompletedTask;
    }
}
