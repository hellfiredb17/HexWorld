using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HawkNet.Backend;
using HawkNet.Backend.Supabase;
using HawkNet.Core.Client;
using HawkNet.Desktop.Services;
using HawkNet.Desktop.Views;
using Xunit;

namespace HawkNet.Tests;

[Collection(HeadlessDesktopCollection.Name)]
public sealed class GameLifecycleIntegrationTests
{
    private const int Interrupted = 77;
    private const string Owner = "host@example.test";
    private const string Returning = "returning@example.test";
    private sealed record Checkpoint(Guid Game, Guid Other, int PlayerId, RunningInstance[] Rows);

    private static string Profile(string root) => Path.Combine(root, "profile.json");

    // End the entire child process while the player is connected. No ShutdownAsync or disposal runs.
    private static async Task Main(string[] args)
    {
        if (args is not ["--interrupt-host", var root])
        {
            return;
        }
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var token = deadline.Token;
        var service = new DirectoryService();
        using var http = new HttpClient(service);
        var session = await Backend(http).SignInAsync(Owner, "fixture", token);
        var games = new DesktopGameManagement(() => session, Profile(root), root);
        var game = await games.CreateAsync("Island", token: token);
        var other = await games.CreateAsync("Mountain", token: token);
        using var player = await JoinAsync(http, Returning, game, token);
        await games.SaveAsync(game, token);
        var checkpoint = new Checkpoint(game, other, player.PlayerId!.Value, service.Rows.Values.ToArray());
        await File.WriteAllTextAsync(Path.Combine(root, "checkpoint.json"), JsonSerializer.Serialize(checkpoint), token);
        Environment.Exit(Interrupted);
    }

    /// <summary>Reclaims a saved character after process death and ends only the confirmed game.</summary>
    [Fact]
    public async Task InterruptedGameCanBeReclaimedAndEnded()
    {
        using var ui = HeadlessUnitTestSession.StartNew(typeof(OperatorDesktopFlowTests));
        string root = Directory.CreateTempSubdirectory().FullName;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var token = deadline.Token;
        try
        {
            var source = Path.Combine(AppContext.BaseDirectory, "../../../../Desktop/Config/game-server.json");
            var config = System.Text.Json.Nodes.JsonNode.Parse(await File.ReadAllTextAsync(source, token))!;
            config["Server"]!["Host"] = "127.0.0.1";
            config["Server"]!["AdvertisedHost"] = "127.0.0.1";
            config["Server"]!["AllowedIPs"] = new System.Text.Json.Nodes.JsonArray("127.0.0.1");
            config["Server"]!["UseTls"] = false;
            config["Server"]!["MaxPlayers"] = 2;
            config["Networking"]!["Protocol"] = "Tcp";
            await File.WriteAllTextAsync(Profile(root), config.ToJsonString(), token);
            var saved = await InterruptAsync(root, token);
            var service = new DirectoryService();
            foreach (var row in saved.Rows)
            {
                Assert.True(service.Rows.TryAdd(row.Id, row));
            }
            Assert.Equal(2, service.Rows.Count);
            using var http = new HttpClient(service);
            var backend = Backend(http);
            var session = await backend.SignInAsync(Owner, "fixture", token);
            var games = new DesktopGameManagement(() => session, Profile(root), root);
            try
            {
                Assert.Equal(2, (await games.ListInterruptedAsync(token)).Count);
                await games.RecoverAsync(saved.Game, token);
                Assert.Equal(saved.Other, Assert.Single(await games.ListInterruptedAsync(token)).Id);
                await games.RecoverAsync(saved.Other, token);
                using var newcomer = await JoinAsync(http, "new@example.test", saved.Game, token);
                Assert.NotEqual(saved.PlayerId, newcomer.PlayerId);
                using var returning = await JoinAsync(http, Returning, saved.Game, token);
                Assert.Equal(saved.PlayerId, returning.PlayerId);
                using var survivor = await JoinAsync(http, Returning, saved.Other, token);
                while (true)
                {
                    var rows = await games.ListLocalAsync(token);
                    if (rows.Single(row => row.Id == saved.Game).Capacity?.RegisteredPlayers == 2 &&
                        rows.Single(row => row.Id == saved.Other).Capacity?.RegisteredPlayers == 1)
                    {
                        break;
                    }
                    await Task.Delay(20, token);
                }
                await ConfirmAsync(ui, Backend(http), games, saved, survivor, newcomer, returning, token);
            }
            finally
            {
                await games.ShutdownAsync().WaitAsync(token);
            }
            Assert.Empty(service.Rows);
            Assert.Empty(service.Tickets);
            var restarted = new DesktopGameManagement(() => session, Profile(root), root);
            Assert.Equal(saved.Other, Assert.Single(await restarted.ListInterruptedAsync(token)).Id);
            await restarted.ShutdownAsync();
        }
        finally
        {
            Directory.Delete(root, true);
            // A dispatch continuation can run inline. Let that callback exit before disposing the UI session.
            await Task.Yield();
        }
    }

    private static async Task<Checkpoint> InterruptAsync(string root, CancellationToken token)
    {
        var info = new ProcessStartInfo("dotnet")
        {
            ArgumentList = { typeof(GameLifecycleIntegrationTests).Assembly.Location, "--interrupt-host", root },
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true
        };
        using var child = Process.Start(info)!;
        var errors = child.StandardError.ReadToEndAsync(token);
        try
        {
            await child.WaitForExitAsync(token);
            Assert.True(child.ExitCode == Interrupted, await errors);
        }
        finally
        {
            if (!child.HasExited)
            {
                child.Kill();
                await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
            }
        }
        return JsonSerializer.Deserialize<Checkpoint>(await File.ReadAllTextAsync(Path.Combine(root, "checkpoint.json"), token))!;
    }

    private static OperatorUrlAndKeyBackend Backend(HttpClient http) =>
        new(http, new Uri("https://integration.example.test/"), "sb_publishable_fixture");

    private static async Task<GameClient> JoinAsync(HttpClient http, string email, Guid id, CancellationToken token)
    {
        using var player = new PlayerAccountSession(Backend(http).SignInAsync);
        await player.SignInAsync(email, "fixture", token);
        var game = (await player.ListJoinableGamesAsync(token)).Single(row => row.Id == id);
        var client = new GameClient(new GameClientConfig
        {
            Server = new GameClientServerSettings { Host = game.Host, Port = game.Port },
            JoinTicket = await player.IssueGameTicketAsync(game.Id, token)
        });
        try
        {
            await client.ConnectAsync(token);
            return client;
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    private static async Task ConfirmAsync(HeadlessUnitTestSession ui, OperatorUrlAndKeyBackend backend, DesktopGameManagement games,
        Checkpoint saved, GameClient survivor, GameClient newcomer, GameClient returning, CancellationToken token)
    {
        await ui.Dispatch<bool>(async () =>
        {
            var home = new OperatorDirectoryView(() => backend, games);
            var window = Desktop.DesktopHost.CreateServerMainWindow(home);
            T Find<T>(string name) where T : Control => home.FindControl<T>(name)!;
            void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            async Task WaitAsync(Func<bool> ready)
            {
                while (!ready())
                {
                    await Task.Delay(10, token);
                }
            }
            window.Show();
            try
            {
                await WaitAsync(() => Find<Border>("LoginPage").IsVisible && home.IsEnabled);
                Find<TextBox>("EmailBox").Text = Owner;
                Find<TextBox>("PasswordBox").Text = "fixture";
                Click(Find<Button>("SubmitButton"));
                await WaitAsync(() => home.IsEnabled && Find<Grid>("Dashboard").IsVisible);
                Dispatcher.UIThread.RunJobs();
                home.UpdateLayout();
                Click(Find<ItemsControl>("Instances").GetVisualDescendants().OfType<Button>()
                    .Single(button => button.Content as string == "End game" &&
                        button.DataContext is DirectoryGame row && row.Instance.Id == saved.Game));
                await WaitAsync(() => Find<StackPanel>("EndGamePage").IsVisible && home.IsEnabled);
                Assert.Equal(2, (await games.ListLocalAsync(token)).Count);
                Click(Find<Button>("ConfirmEndGameButton"));
                await WaitAsync(() => home.IsEnabled && Find<Grid>("Dashboard").IsVisible);
                Assert.Equal(saved.Other, Assert.Single(await backend.ListJoinableGamesAsync(token)).Id);
                Assert.Equal(saved.Other, Assert.Single(await games.ListLocalAsync(token)).Id);
                await WaitAsync(() => !newcomer.IsConnected && !returning.IsConnected);
                Assert.True(survivor.IsConnected);
                return true;
            }
            finally
            {
                await games.ShutdownAsync().WaitAsync(token);
                window.Close();
            }
        }, CancellationToken.None);
    }

    // The simulated service retains registrations across the crash, just as a remote directory would.
    private sealed class DirectoryService : HttpMessageHandler
    {
        private static readonly JsonSerializerOptions _json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
        private readonly ConcurrentDictionary<(Guid Game, Guid Account), byte> _registered = new();
        internal ConcurrentDictionary<Guid, RunningInstance> Rows { get; } = new();
        internal ConcurrentDictionary<Guid, (Guid Game, Guid Player)> Tickets { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            string action = request.RequestUri!.Segments.Last();
            var body = request.Content is null ? default : await request.Content.ReadFromJsonAsync<JsonElement>(token);
            if (action == "token")
            {
                Assert.Equal("fixture", body.GetProperty("password").GetString());
                var account = body.GetProperty("email").GetString() switch
                {
                    Owner => new Guid(1, 0, 0, new byte[8]),
                    Returning => new Guid(2, 0, 0, new byte[8]),
                    "new@example.test" => new Guid(3, 0, 0, new byte[8]),
                    _ => throw new InvalidOperationException("Unknown account")
                };
                return Reply(new { access_token = account.ToString(), refresh_token = "fixture", expires_in = 3600, user = new { id = account } });
            }
            if (action is "running_operator_instances" or "list_joinable_games")
            {
                return Reply(request.RequestUri.Query.Contains("id=gt.") ? Array.Empty<RunningInstance>() : Rows.Values.ToArray());
            }
            var identity = Guid.Parse(request.Headers.Authorization!.Parameter!);
            var id = body.GetProperty("p_instance_id").GetGuid();
            if (action == "issue_game_ticket")
            {
                Assert.True(Rows.ContainsKey(id));
                var ticket = Guid.NewGuid();
                Tickets[ticket] = (id, identity);
                return Reply(ticket);
            }
            Assert.Equal(new Guid(1, 0, 0, new byte[8]), identity);
            switch (action)
            {
                case "register_game_instance":
                    string Read(string key) => body.GetProperty(key).GetString()!;
                    return Reply(Rows.TryAdd(id, new RunningInstance(id, Read("p_world_id"), Read("p_server_name"),
                        Read("p_host"), body.GetProperty("p_port").GetInt32(), Read("p_transport"), 0,
                        body.GetProperty("p_max_players").GetInt32())));
                case "unregister_game_instance":
                    return Reply(Rows.TryRemove(id, out _));
                case "publish_game_capacity":
                    return Reply(Rows.ContainsKey(id));
                case "register_game_players":
                    foreach (var account in body.GetProperty("p_players").EnumerateArray())
                    {
                        _registered.TryAdd((id, account.GetGuid()), 0);
                    }
                    return Reply(_registered.Keys.Count(entry => entry.Game == id));
                case "consume_game_ticket":
                    Assert.True(Tickets.TryRemove(body.GetProperty("p_ticket").GetGuid(), out var claim));
                    Assert.Equal(id, claim.Game);
                    return Reply(claim.Player);
                default:
                    throw new InvalidOperationException(action);
            }
        }

        private static HttpResponseMessage Reply(object value) =>
            new(HttpStatusCode.OK) { Content = JsonContent.Create(value, options: _json) };
    }
}

