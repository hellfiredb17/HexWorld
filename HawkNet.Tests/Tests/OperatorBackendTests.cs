using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HawkNet.Backend;
using HawkNet.Backend.Supabase;
using Xunit;

namespace HawkNet.Tests;

public sealed class OperatorBackendTests
{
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
