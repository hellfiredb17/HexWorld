using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HawkNet.Backend;
using HawkNet.Backend.Supabase;
using Xunit;

namespace HawkNet.Tests;

public sealed class OperatorBackendTests
{
    /// <summary>Verifies that expired host credentials can only be renewed for the original operator.</summary>
    [Fact]
    public async Task HostedSessionRecoveryRejectsWrongOwnerAndResumesHeartbeat()
    {
        Guid owner = Guid.NewGuid();
        Task<HttpResponseMessage> Login(Guid id, int seconds) => Reply(HttpStatusCode.OK, new
        {
            access_token = "owner", refresh_token = "refresh", expires_in = seconds, user = new { id }
        });
        var handler = new ScriptedHandler(_ => Login(owner, 1), _ => Reply(HttpStatusCode.BadRequest),
            _ => Login(Guid.NewGuid(), 3600), _ => Login(owner, 3600), _ => Reply(HttpStatusCode.OK, true));
        using var http = new HttpClient(handler);
        Task<IOperatorSession> SignInAsync(CancellationToken token) => Backend(http).SignInAsync("name", "pass", token);
        var initial = (IHostedGameSession)await SignInAsync(default);
        var recovery = new HostedSessionRecovery(initial, SignInAsync);
        var key = new GameInstanceKey("world", "game", "localhost", 8001, "tcp");
        Guid id = Guid.NewGuid();
        await recovery.RenewIfRequiredAsync(default);
        await Assert.ThrowsAsync<OperatorSignInRequiredException>(() => initial.RegisterAsync(id, key, 2, default));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => recovery.RenewIfRequiredAsync(new CancellationToken(true)));
        await Assert.ThrowsAsync<OperatorSignInRequiredException>(() => recovery.RenewIfRequiredAsync(default));
        Assert.Same(initial, recovery.Current);
        await recovery.RenewIfRequiredAsync(default);
        Assert.Equal(owner, recovery.Current.OwnerId);
        Assert.True((await recovery.Current.HeartbeatAsync(id, key, 0, default)).Success);
        Assert.Empty(handler.Steps);
    }

    /// <summary>Verifies that two ready games publish their original stable identities through the authenticated session.</summary>
    [Fact]
    public async Task HostedSessionPublishesIndependentGameIdentities()
    {
        var owner = Guid.NewGuid();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var published = new Dictionary<int, Guid>();
        async Task<HttpResponseMessage> CaptureAsync(HttpRequestMessage request)
        {
            var body = await request.Content!.ReadFromJsonAsync<JsonElement>();
            published.Add(body.GetProperty("p_port").GetInt32(), body.GetProperty("p_instance_id").GetGuid());
            return await Reply(HttpStatusCode.OK, true);
        }
        var handler = new ScriptedHandler(_ => Reply(HttpStatusCode.OK, new
        {
            access_token = "owner", refresh_token = "refresh", expires_in = 3600, user = new { id = owner }
        }), CaptureAsync, CaptureAsync);
        using var http = new HttpClient(handler);
        var session = Assert.IsAssignableFrom<IHostedGameSession>(await Backend(http).SignInAsync("name", "pass", default));
        Assert.Equal(owner, session.OwnerId);
        var results = await Task.WhenAll(
            session.RegisterAsync(first, new("world", "first", "localhost", 8001, "tcp"), 4, default),
            session.RegisterAsync(second, new("world", "second", "localhost", 8002, "tcp"), 4, default));
        Assert.All(results, result => Assert.True(result.Success));
        Assert.Equal(first, published[8001]);
        Assert.Equal(second, published[8002]);
    }

    /// <summary>Accepts a repeated cleanup only when the operator's game is already absent.</summary>
    [Fact]
    public async Task RepeatedCleanupChecksForRemainingRegistration()
    {
        Guid id = Guid.NewGuid();
        var handler = new ScriptedHandler(_ => Reply(HttpStatusCode.OK, new
        {
            access_token = "owner", refresh_token = "refresh", expires_in = 3600, user = new { id = Guid.NewGuid() }
        }), _ => Reply(HttpStatusCode.OK, false), request =>
        {
            Assert.Contains($"game_sessions?select=id&id=eq.{id:D}", request.RequestUri!.PathAndQuery);
            return Reply(HttpStatusCode.OK, new[] { new { id } });
        }, _ => Reply(HttpStatusCode.OK, false), _ => Reply(HttpStatusCode.OK, Array.Empty<object>()));
        using var http = new HttpClient(handler);
        var session = Assert.IsAssignableFrom<IHostedGameSession>(await Backend(http).SignInAsync("name", "pass", default));
        var key = new GameInstanceKey("world", "name", "localhost", 8001, "tcp");
        Assert.False((await session.UnregisterAsync(id, key, default)).Success);
        Assert.True((await session.UnregisterAsync(id, key, default)).Success);
    }

    /// <summary>Verifies first run, persistence, and removal using a temporary per-user config folder.</summary>
    [Fact]
    public async Task OperatorConfigSupportsFirstRunSaveReloadAndRemoval()
    {
        using var files = new TemporaryConfigDirectory();
        using var operatorClient = new Operator();
        string path = Path.Combine(files.Path, "operator.json");
        string backendPath = Path.Combine(files.Path, "backend.json");

        var result = await operatorClient.ConfigureFromFileAsync(path);

        Assert.True(result.Success, result.ErrorMessage);
        Assert.False(operatorClient.IsReady);
        Assert.False(File.Exists(backendPath));
        using (var initial = JsonDocument.Parse(await File.ReadAllTextAsync(path)))
        {
            Assert.False(initial.RootElement.GetProperty("allowAutoRedirect").GetBoolean());
            Assert.Equal(15, initial.RootElement.GetProperty("timeoutRequestInSec").GetInt32());
            Assert.Equal(JsonValueKind.Null, initial.RootElement.GetProperty("operatorBackendPath").ValueKind);
        }

        await File.WriteAllTextAsync(path, """{"timeoutRequestInSec":23,"allowAutoRedirect":true}""");
        var values = new Dictionary<string, string>
        {
            ["projectUrl"] = "https://example.test",
            ["publishableKey"] = "sb_publishable_test",
            ["unused"] = "ignored"
        };
        var saved = await operatorClient.SaveBackendAsync(path, SignInType.UrlAndKey, "Display name only", values);
        Assert.True(saved.Success, saved.ErrorMessage);
        using (var backend = JsonDocument.Parse(await File.ReadAllTextAsync(backendPath)))
        {
            Assert.Equal("UrlAndKey", backend.RootElement.GetProperty("signin").GetString());
            Assert.Equal("Display name only", backend.RootElement.GetProperty("provider").GetString());
            Assert.False(backend.RootElement.TryGetProperty("unused", out _));
        }

        using var reopened = new Operator();
        var reloaded = await reopened.ConfigureFromFileAsync(path);
        Assert.True(reloaded.Success, reloaded.ErrorMessage);
        var first = Assert.IsType<OperatorUrlAndKeyBackend>(reopened.CreateBackend());
        Assert.IsType<SupabaseAccountProvider>(reopened.CreateAccountProvider());
        Assert.NotSame(first, reopened.CreateBackend());

        var removed = await reopened.RemoveBackendAsync(path);
        Assert.True(removed.Success, removed.ErrorMessage);
        Assert.False(reopened.IsReady);
        Assert.False(File.Exists(backendPath));
        using var updated = JsonDocument.Parse(await File.ReadAllTextAsync(path));
        Assert.Equal(JsonValueKind.Null, updated.RootElement.GetProperty("operatorBackendPath").ValueKind);
        Assert.True(updated.RootElement.GetProperty("allowAutoRedirect").GetBoolean());
        Assert.Equal(23, updated.RootElement.GetProperty("timeoutRequestInSec").GetInt32());
    }

    /// <summary>Checks sign-in, token refresh, ownership-safe retries, and unsuccessful deletes.</summary>
    [Fact]
    public async Task InstanceMutationsUseAuthenticatedOwnerAndStableLaunchId()
    {
        var ids = new List<Guid>();
        var handler = new ScriptedHandler(_ => Task.FromResult(Grant("old")),
            async request =>
            {
                Assert.Equal("Bearer old", request.Headers.Authorization?.ToString());
                ids.Add((await request.Content!.ReadFromJsonAsync<JsonElement>()).GetProperty("p_instance_id").GetGuid());
                return await Reply(HttpStatusCode.Unauthorized);
            },
            _ => Task.FromResult(Grant("fresh")),
            async request =>
            {
                Assert.Equal("Bearer fresh", request.Headers.Authorization?.ToString());
                Assert.Equal("/rest/v1/rpc/register_game_instance", request.RequestUri!.AbsolutePath);
                var data = await request.Content!.ReadFromJsonAsync<JsonElement>();
                Assert.Equal(ids.Single(), data.GetProperty("p_instance_id").GetGuid());
                Assert.Equal("tcp", data.GetProperty("p_transport").GetString());
                Assert.False(data.TryGetProperty("owner_id", out _));
                return await Reply(HttpStatusCode.OK, true);
            },
            async request =>
            {
                Assert.Equal("/rest/v1/rpc/unregister_game_instance", request.RequestUri!.AbsolutePath);
                var data = await request.Content!.ReadFromJsonAsync<JsonElement>();
                Assert.Equal(ids.Single(), data.GetProperty("p_instance_id").GetGuid());
                return await Reply(HttpStatusCode.OK, false);
            },
            _ => Reply(HttpStatusCode.NoContent));
        using var http = new HttpClient(handler);
        var backend = Backend(http);
        Task<ResponseStatus> Register(CancellationToken token = default) =>
            backend.RegisterInstanceAsync("world", "name", "::1", 7777, "TCP", 8, token);

        Assert.False((await Register()).Success);
        var session = await backend.SignInAsync("operator", "test", default);
        Assert.Equal(new ResponseStatus(true, string.Empty), await Register());
        var missing = await backend.UnregisterInstanceAsync("world", "name", "::1", 7777, "tcp", default);
        Assert.False(missing.Success);
        Assert.False(string.IsNullOrWhiteSpace(missing.ErrorMessage));
        await session.SignOutAsync(default);
        Assert.False((await Register()).Success);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Register(new CancellationToken(true)));
        Assert.Empty(handler.Steps);
    }

    /// <summary>Verifies that signup returns a session only when email confirmation permits immediate sign-in.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RegistrationUsesSignupAndHonorsEmailConfirmation(bool immediateSession)
    {
        using var http = new HttpClient(new ScriptedHandler(async request =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("/auth/v1/signup", request.RequestUri!.PathAndQuery);
            var body = await request.Content!.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("operator@example.test", body.GetProperty("email").GetString());
            Assert.Equal("test password", body.GetProperty("password").GetString());
            return immediateSession ? Grant("new") : await Reply(HttpStatusCode.OK, new { id = Guid.NewGuid() });
        }));
        var session = await Backend(http).RegisterAsync(" operator@example.test ", "test password", default);
        Assert.Equal(immediateSession, session is not null);
    }

    /// <summary>Verifies that an unauthorized directory read refreshes credentials and resumes pagination.</summary>
    [Fact]
    public async Task SignInAndListRotatesTokenOnUnauthorizedAndReturnsDirectoryRows()
    {
        Guid id = Guid.NewGuid();
        var handler = new ScriptedHandler(
            async request =>
            {
                Assert.Equal("https://operator.test/auth/v1/token?grant_type=password", request.RequestUri!.AbsoluteUri);
                var body = await request.Content!.ReadFromJsonAsync<JsonElement>();
                Assert.Equal("operator@example.test", body.GetProperty("email").GetString());
                Assert.Equal("test password", body.GetProperty("password").GetString());
                Assert.Null(request.Headers.Authorization);
                return Grant("first");
            },
            request =>
            {
                Assert.Equal("Bearer first", request.Headers.Authorization?.ToString());
                return Reply(HttpStatusCode.Unauthorized);
            },
            async request =>
            {
                Assert.Equal("?grant_type=refresh_token", request.RequestUri!.Query);
                var body = await request.Content!.ReadFromJsonAsync<JsonElement>();
                Assert.Equal("first-refresh", body.GetProperty("refresh_token").GetString());
                return Grant("second");
            },
            request =>
            {
                Assert.Equal(HttpMethod.Get, request.Method);
                Assert.Equal("Bearer second", request.Headers.Authorization?.ToString());
                Assert.Equal("/rest/v1/running_operator_instances", request.RequestUri!.AbsolutePath);
                return Reply(HttpStatusCode.OK, new[] { new { id, world_id = "world", server_name = "Island",
                    host = "localhost", port = 7777, transport = "udp", current_players = 2, max_players = 3 } });
            },
            request =>
            {
                Assert.Contains($"id=gt.{id}", request.RequestUri!.Query);
                return Reply(HttpStatusCode.OK, Array.Empty<object>());
            },
            request =>
            {
                Assert.Equal("/auth/v1/logout?scope=local", request.RequestUri!.PathAndQuery);
                Assert.Equal("Bearer second", request.Headers.Authorization?.ToString());
                return Reply(HttpStatusCode.NoContent);
            });
        using var http = new HttpClient(handler);
        var session = await Backend(http).SignInAsync("operator@example.test", "test password", default);
        Assert.Equal(new RunningInstance(id, "world", "Island", "localhost", 7777, "udp", 2, 3),
            Assert.Single(await session.ListRunningInstancesAsync(default)));
        await session.SignOutAsync(default);
        await Assert.ThrowsAsync<OperatorSignInRequiredException>(() => session.ListRunningInstancesAsync(default));
        Assert.Empty(handler.Steps);
    }

    /// <summary>Verifies that a missing directory schema produces a different result from an empty directory.</summary>
    [Fact]
    public async Task MissingSchemaIsDistinguishedFromEmptyDirectory()
    {
        using var http = new HttpClient(new ScriptedHandler(_ => Task.FromResult(Grant("valid")),
            _ => Reply(HttpStatusCode.NotFound), _ => Reply(HttpStatusCode.OK, Array.Empty<object>())));
        var session = await Backend(http).SignInAsync("user", "test", default);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => session.ListRunningInstancesAsync(default));
        Assert.Contains("migration", error.Message);
        Assert.Empty(await session.ListRunningInstancesAsync(default));
    }

    /// <summary>Verifies that a rejected token refresh invalidates the session and requires a new sign-in.</summary>
    [Fact]
    public async Task ExpiringSessionWithRejectedRefreshRequiresSignIn()
    {
        using var http = new HttpClient(new ScriptedHandler(_ => Task.FromResult(Grant("old", 1)),
            request =>
            {
                Assert.Equal("?grant_type=refresh_token", request.RequestUri!.Query);
                return Reply(HttpStatusCode.BadRequest);
            }));
        var session = await Backend(http).SignInAsync("user", "test", default);
        await Assert.ThrowsAsync<OperatorSignInRequiredException>(() => session.ListRunningInstancesAsync(default));
        await Assert.ThrowsAsync<OperatorSignInRequiredException>(() => session.ListRunningInstancesAsync(default));
    }

    /// <summary>Checks typed outcomes and the browser recovery request on the Supabase account adapter.</summary>
    [Fact]
    public async Task SupabaseAccountContractsMapProviderResponses()
    {
        using var http = new HttpClient(new ScriptedHandler(
            _ => Task.FromResult(Grant("signin")),
            _ => Reply(HttpStatusCode.BadRequest),
            _ => Reply(HttpStatusCode.OK, new { id = Guid.NewGuid() }),
            _ => Task.FromResult(Grant("signup")),
            _ => Reply(HttpStatusCode.UnprocessableEntity, new { msg = "Password rejected." }),
            async request =>
            {
                Assert.Equal(HttpMethod.Post, request.Method);
                Assert.Equal("/auth/v1/recover", request.RequestUri!.PathAndQuery);
                Assert.Null(request.Headers.Authorization);
                var body = await request.Content!.ReadFromJsonAsync<JsonElement>();
                Assert.Equal("player@example.test", body.GetProperty("email").GetString());
                return await Reply(HttpStatusCode.OK);
            },
            _ => Reply(HttpStatusCode.TooManyRequests),
            _ => Reply(HttpStatusCode.ServiceUnavailable)));
        IAccountProvider accounts = new SupabaseAccountProvider(Backend(http));
        const string email = " player@example.test ";
        Assert.IsType<AccountResult.Authenticated>(await accounts.SignInAsync(email, "valid", default));
        Assert.IsType<AccountResult.Rejected>(await accounts.SignInAsync(email, "invalid", default));
        Assert.IsType<AccountResult.EmailConfirmationRequired>(await accounts.RegisterAsync(email, "valid", default));
        Assert.IsType<AccountResult.Authenticated>(await accounts.RegisterAsync(email, "valid", default));
        Assert.IsType<AccountResult.Rejected>(await accounts.RegisterAsync(email, "weak", default));
        Assert.IsType<RecoveryRequestResult.Accepted>(await accounts.RequestPasswordResetAsync(email, default));
        Assert.IsType<RecoveryRequestResult.Rejected>(await accounts.RequestPasswordResetAsync(email, default));
        await Assert.ThrowsAsync<HttpRequestException>(() => accounts.RequestPasswordResetAsync(email, default));
    }

    /// <summary>Verifies the directory uses the limited read RPC and returns the advertised endpoint.</summary>
    [Fact]
    public async Task DirectoryReadsAdvertisedConnectionWithoutAnOperatorSession()
    {
        var id = Guid.NewGuid();
        using var http = new HttpClient(new ScriptedHandler(request =>
        {
            Assert.Equal("/rest/v1/rpc/list_joinable_games?order=id&limit=100", request.RequestUri!.PathAndQuery);
            Assert.Null(request.Headers.Authorization);
            return Reply(HttpStatusCode.OK, new[] { new { id, server_name = "Island", host = "games.example.test", port = 8012, transport = "udp" } });
        }, request =>
        {
            Assert.Contains($"id=gt.{id:D}", request.RequestUri!.Query);
            return Reply(HttpStatusCode.OK, Array.Empty<object>());
        }));
        Assert.Equal(new JoinableGame(id, "Island", "games.example.test", 8012, "udp"),
            Assert.Single(await Backend(http).ListJoinableGamesAsync(default)));
    }

    /// <summary>Publishes disconnected occupants and authenticates the reserved game search before selection.</summary>
    [Fact]
    public async Task ReservedSearchUsesPlayerCredentials()
    {
        var id = Guid.NewGuid();
        var player = Guid.NewGuid();
        using var http = new HttpClient(new ScriptedHandler(
            _ => Task.FromResult(Grant("host")),
            async request =>
            {
                Assert.Equal("/rest/v1/rpc/publish_game_capacity", request.RequestUri!.AbsolutePath);
                var body = await request.Content!.ReadFromJsonAsync<JsonElement>();
                Assert.Equal(0, body.GetProperty("p_connected").GetInt32());
                Assert.Equal(player, body.GetProperty("p_accounts")[0].GetGuid());
                return await Reply(HttpStatusCode.OK, true);
            },
            _ => Task.FromResult(Grant("player")),
            request =>
            {
                Assert.Equal("Bearer player", request.Headers.Authorization!.ToString());
                return Reply(HttpStatusCode.OK, new[] { new { id, server_name = "Solo", host = "games.example.test", port = 8012, transport = "tcp" } });
            },
            _ => Reply(HttpStatusCode.OK, Array.Empty<object>()),
            request =>
            {
                Assert.Equal("/rest/v1/rpc/issue_game_ticket", request.RequestUri!.AbsolutePath);
                return Reply(HttpStatusCode.OK, Guid.NewGuid());
            },
            _ => Reply(HttpStatusCode.OK, Guid.NewGuid()),
            request =>
            {
                Assert.Equal("/auth/v1/logout?scope=local", request.RequestUri!.PathAndQuery);
                return Reply(HttpStatusCode.OK);
            }));
        var backend = Backend(http);
        var host = Assert.IsAssignableFrom<IGameCapacitySession>(await backend.SignInAsync("host", "fixture", default));
        Assert.True((await host.PublishCapacityAsync(id, new("world", "Solo", "games.example.test", 8012, "tcp"), 0, [player], default)).Success);
        using var directory = new Desktop.Services.DesktopClientServerDiscovery(directory: backend);
        var setup = new CoreUx.Client.ViewModels.ConnectionSetupViewModel(new Core.Client.GameClientConfig(), new CoreUx.Client.Services.MockClientLauncher(), directory)
        {
            PlayerEmail = "player@example.test",
            PlayerPassword = "fixture"
        };
        setup.SelectedServer = new CoreUx.Client.ViewModels.FoundServerViewModel(new CoreUx.Client.Services.FoundServer
        {
            Name = "Old", Host = "localhost", Port = 8013, InstanceId = Guid.NewGuid()
        });
        setup.PlayerPassword = "fixture";
        setup.FindPlayerGamesCommand.Execute(null);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (setup.IsSearching)
        {
            await Task.Delay(10, timeout.Token);
        }
        Assert.Empty(setup.PlayerPassword);
        Assert.Null(setup.SelectedServer);
        setup.SelectedServer = Assert.Single(setup.FoundServers);
        Assert.Equal(id, setup.SelectedServer.InstanceId);
        Assert.True(setup.IsPlayerSignedIn);
        var connected = new TaskCompletionSource<Core.Client.GameClientConfig>();
        setup.Connected += (_, config) => connected.TrySetResult(config);
        setup.ConnectFailed += (_, error) => connected.TrySetException(new InvalidOperationException(error));
        setup.ConnectCommand.Execute(null);
        var first = await connected.Task.WaitAsync(timeout.Token);
        Assert.NotNull(first.JoinTicket);
        Assert.NotEqual(first.JoinTicket, await directory.Player.IssueGameTicketAsync(id, timeout.Token));
        while (setup.IsConnecting)
        {
            await Task.Delay(10, timeout.Token);
        }
        setup.SignOutPlayerCommand.Execute(null);
        while (!setup.SignOutPlayerCommand.CanExecute(null))
        {
            await Task.Delay(10, timeout.Token);
        }
        Assert.Equal("Signed out.", setup.StatusMessage);
        Assert.False(setup.IsPlayerSignedIn);
        Assert.Empty(setup.PlayerEmail);
        Assert.Empty(setup.FoundServers);
        Assert.Null(setup.SelectedServer);
        await Assert.ThrowsAsync<OperatorSignInRequiredException>(() => directory.Player.IssueGameTicketAsync(id, timeout.Token));
    }

    /// <summary>Renews an expired player grant and prompts again only after rejection.</summary>
    [Fact]
    public async Task PlayerRenewalDistinguishesCancellationAndRejectedRefresh()
    {
        var id = Guid.NewGuid();
        using var http = new HttpClient(new ScriptedHandler(
            _ => Task.FromResult(Grant("first", 1)),
            request =>
            {
                Assert.Equal("?grant_type=refresh_token", request.RequestUri!.Query);
                return Task.FromResult(Grant("renewed"));
            },
            request =>
            {
                Assert.Equal("Bearer renewed", request.Headers.Authorization!.ToString());
                return Reply(HttpStatusCode.OK, id);
            },
            _ => Reply(HttpStatusCode.Unauthorized),
            _ => Reply(HttpStatusCode.BadRequest)));
        using var directory = new Desktop.Services.DesktopClientServerDiscovery(directory: Backend(http));
        var player = directory.Player;
        await player.SignInAsync("player@example.test", "fixture", default);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => player.IssueGameTicketAsync(id, new CancellationToken(true)));
        Assert.Equal("player@example.test", player.Email);
        Assert.Equal(id, await player.IssueGameTicketAsync(id, default));
        var config = new Core.Client.GameClientConfig();
        var setup = new CoreUx.Client.ViewModels.ConnectionSetupViewModel(config, new CoreUx.Client.Services.MockClientLauncher(), directory);
        var row = new CoreUx.Client.ViewModels.FoundServerViewModel(new CoreUx.Client.Services.FoundServer
        {
            InstanceId = id, Name = "Private", Host = "example.test", Port = 8123, Protocol = Core.Server.TransportProtocol.Tcp
        });
        setup.FoundServers.Add(row);
        setup.SelectedServer = row;
        var failure = new TaskCompletionSource<string>();
        setup.ConnectFailed += (_, reason) => failure.TrySetResult(reason);
        setup.ConnectCommand.Execute(null);
        Assert.Contains("Sign in again", await failure.Task.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Empty(setup.FoundServers);
        Assert.Null(setup.SelectedServer);
        Assert.Equal(config.Server.Host, setup.Host);
        Assert.Equal(config.Server.Port, setup.Port);
        Assert.Null(player.Email);
    }

    /// <summary>Verifies sign-in supplies only a one-use ticket to the selected game and clears the password.</summary>
    [Fact]
    public async Task PlayerSignInBindsTicketToSelectedGame()
    {
        var id = Guid.NewGuid();
        var ticket = Guid.NewGuid();
        using var http = new HttpClient(new ScriptedHandler(
            _ => Reply(HttpStatusCode.OK, new[] { new { id, server_name = "Island", host = "games.example.test", port = 8012, transport = "udp" } }),
            _ => Reply(HttpStatusCode.OK, Array.Empty<object>()),
            request =>
            {
                Assert.Equal("/auth/v1/token?grant_type=password", request.RequestUri!.PathAndQuery);
                return Task.FromResult(Grant("player"));
            },
            async request =>
            {
                Assert.Equal("Bearer player", request.Headers.Authorization!.ToString());
                Assert.Equal("/rest/v1/rpc/issue_game_ticket", request.RequestUri!.AbsolutePath);
                var body = await request.Content!.ReadFromJsonAsync<JsonElement>();
                Assert.Equal(id, body.GetProperty("p_instance_id").GetGuid());
                return await Reply(HttpStatusCode.OK, ticket);
            }));
        var directory = new Desktop.Services.DesktopClientServerDiscovery(directory: Backend(http));
        var launcher = new CoreUx.Client.Services.MockClientLauncher();
        var setup = new CoreUx.Client.ViewModels.ConnectionSetupViewModel(new Core.Client.GameClientConfig(), launcher, directory);
        var server = Assert.Single(await directory.FindGamesAsync(default));
        setup.SelectedServer = new CoreUx.Client.ViewModels.FoundServerViewModel(server);
        setup.PlayerEmail = "player@example.test";
        setup.PlayerPassword = "fixture";
        var connected = new TaskCompletionSource<Core.Client.GameClientConfig>();
        setup.Connected += (_, config) => connected.TrySetResult(config);
        setup.ConnectFailed += (_, error) => connected.TrySetException(new InvalidOperationException(error));
        setup.ConnectCommand.Execute(null);
        await connected.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Empty(setup.PlayerPassword);
        Assert.Equal(ticket, launcher.LastConfig!.JoinTicket);
        Assert.Equal("games.example.test", launcher.LastConfig.Server.Host);
        Assert.Equal(8012, launcher.LastConfig.Server.Port);
        Assert.Equal(Core.Server.TransportProtocol.Udp, launcher.LastConfig.Networking.Protocol);
        Assert.DoesNotContain(ticket.ToString(), JsonSerializer.Serialize(launcher.LastConfig));
        Assert.Null(setup.ToConfig().JoinTicket);
    }

    private static OperatorUrlAndKeyBackend Backend(HttpClient http) =>
        new(http, new Uri("https://operator.test"), "sb_publishable_fixture");

    private static HttpResponseMessage Grant(string access, int expires = 3600) => new(HttpStatusCode.OK)
    {
        Content = JsonContent.Create(new { access_token = access, refresh_token = access + "-refresh", expires_in = expires })
    };

    private static Task<HttpResponseMessage> Reply(HttpStatusCode status, object? body = null) =>
        Task.FromResult(new HttpResponseMessage(status) { Content = JsonContent.Create(body) });

    /// <summary>Serves the supplied HTTP response steps in order for backend tests.</summary>
    private sealed class ScriptedHandler(params Func<HttpRequestMessage, Task<HttpResponseMessage>>[] steps) : HttpMessageHandler
    {
        internal Queue<Func<HttpRequestMessage, Task<HttpResponseMessage>>> Steps { get; } = new(steps);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Assert.Equal("sb_publishable_fixture", Assert.Single(request.Headers.GetValues("apikey")));
            return Steps.Dequeue()(request);
        }
    }
}

internal sealed class TemporaryConfigDirectory : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("hawknet-config-").FullName;

    /// <summary>Deletes the test's config files and their temporary directory.</summary>
    public void Dispose()
    {
        File.Delete(System.IO.Path.Combine(Path, "backend.json"));
        File.Delete(System.IO.Path.Combine(Path, "operator.json"));
        Directory.Delete(Path);
    }
}
