using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HawkNet.Backend;
using HawkNet.CoreUx;
using ClanIronSim.CoreUx.WorldBuilder;
using ClanIronSim.CoreUx.WorldBuilder.Views;
using ClanIronSim.CoreUx.WorldBuilder.ViewModels;
using HawkNet.Desktop.Views;
using Xunit;

namespace HawkNet.Tests;

// A headless session installs Avalonia application services while other test collections create controls.
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class HeadlessDesktopCollection
{
    public const string Name = "Headless desktop";
}

[Collection(HeadlessDesktopCollection.Name)]
public sealed class OperatorDesktopFlowTests
{
    /// <summary>Creates the headless Avalonia application used by the operator flow test.</summary>
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UseHeadless(new());

    /// <summary>Verifies the client command line opens the connection setup screen.</summary>
    [Fact]
    public async Task ClientArgumentOpensConnectionSetup()
    {
        using var ui = HeadlessUnitTestSession.StartNew(typeof(OperatorDesktopFlowTests));
        await ui.Dispatch<bool>(() =>
        {
            var window = Desktop.DesktopHost.CreateMainWindow(["CLIENT"]);
            var client = Assert.IsType<HawkNet.CoreUx.Client.ViewModels.ClientMainViewModel>(window.DataContext);
            Assert.Same(client.ConnectionSetup, client.CurrentViewModel);
            window.Close();
            return Task.FromResult(true);
        }, CancellationToken.None);
    }

    /// <summary>Verifies that the map chooses the shortcut destination, tool return and directory button routes.</summary>
    [Fact]
    public async Task DesktopActionsFollowTheSuppliedMap()
    {
        using var ui = HeadlessUnitTestSession.StartNew(typeof(OperatorDesktopFlowTests));
        await ui.Dispatch<bool>(async () =>
        {
            var backend = new TestBackend();
            var home = new OperatorDirectoryView(() => backend, backend);
            var map = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(
                Path.Combine(AppContext.BaseDirectory, "Config", "desktop-ui.json")))!;
            var actions = map["pages"]!["Directory"]!["actions"]!;
            actions["tile-editor"] = actions["WorldBuilder"]!.DeepClone();
            actions["WorldBuilder"] = actions["CreateGame"]!.DeepClone();
            actions["Enter"] = System.Text.Json.Nodes.JsonNode.Parse("""{"stay":true}""");
            var window = Desktop.DesktopHost.CreateServerMainWindow(home, "tile-editor", map.ToJsonString());
            window.Show();
            try
            {
                await WaitUntilAsync(() => home.FindControl<Border>("LoginPage")!.IsVisible && home.IsEnabled);
                Assert.Same(home, window.Content);
                home.FindControl<TextBox>("EmailBox")!.Text = "operator@example.test";
                home.FindControl<TextBox>("PasswordBox")!.Text = "valid";
                Click(home, "SubmitButton");
                await WaitUntilAsync(() => window.Content is WorldBuilderHostView);
                var editor = Assert.IsType<WorldBuilderHostView>(window.Content);
                var builder = Assert.IsType<ClanIronWorldBuilderSession>(editor.DataContext);
                Assert.IsType<WorldBuilderMainMenuViewModel>(builder.CurrentViewModel).BackCommand.Execute(null);
                await WaitUntilAsync(() => ReferenceEquals(window.Content, home) && home.IsEnabled);
                Assert.Empty(home.FindControl<ItemsControl>("Instances")!.Items);
                Click(home, "RefreshButton");
                Assert.Single(home.FindControl<ItemsControl>("Instances")!.Items);
                Click(home, "WorldBuilderButton");
                Assert.True(home.FindControl<StackPanel>("CreateGamePage")!.IsVisible);
            }
            finally
            {
                window.Close();
            }
            return true;
        }, CancellationToken.None);
    }

    /// <summary>Verifies the setup screen can save, edit, and remove a backend before sign-in.</summary>
    [Fact]
    public async Task OperatorSetupCanSaveEditAndRemoveBackend()
    {
        using var files = new TemporaryConfigDirectory();
        using var operatorClient = new Operator();
        using var ui = HeadlessUnitTestSession.StartNew(typeof(OperatorDesktopFlowTests));
        await ui.Dispatch<bool>(async () =>
        {
            var home = new OperatorDirectoryView(operatorClient, Path.Combine(files.Path, "operator.json"));
            var window = Desktop.DesktopHost.CreateServerMainWindow(home);
            window.Show();
            try
            {
                var login = home.FindControl<Border>("LoginPage")!;
                var setupHost = home.FindControl<ContentControl>("BackendSetup")!;
                await WaitUntilAsync(() => setupHost.IsVisible && home.IsEnabled);
                Assert.False(login.IsVisible);
                var setup = Assert.IsType<OperatorBackendSetupView>(setupHost.Content);
                var provider = setup.FindControl<TextBox>("ProviderName")!;
                provider.Text = "Test backend";
                var fields = setup.FindControl<StackPanel>("CredentialFields")!.Children.OfType<TextBox>().ToArray();
                Assert.Equal(2, fields.Length);
                fields[0].Text = "https://example.test";

                Click(setup, "SaveButton");
                await WaitUntilAsync(() => setup.FindControl<TextBlock>("SetupError")!.IsVisible);
                Assert.Equal("Test backend", provider.Text);
                Assert.False(operatorClient.IsReady);

                fields[1].Text = "sb_publishable_ui_test";
                Click(setup, "SaveButton");
                await WaitUntilAsync(() => login.IsVisible);
                Assert.True(operatorClient.IsReady);

                Click(home, "EditBackendButton");
                setup = Assert.IsType<OperatorBackendSetupView>(setupHost.Content);
                provider = setup.FindControl<TextBox>("ProviderName")!;
                Assert.Equal("Test backend", provider.Text);
                provider.Text = "Renamed backend";
                Click(setup, "SaveButton");
                await WaitUntilAsync(() => login.IsVisible);
                Assert.Equal("Renamed backend", operatorClient.BackendConfig?.GetProperty("provider").GetString());

                Click(home, "RemoveBackendButton");
                await WaitUntilAsync(() => setupHost.IsVisible && home.IsEnabled);
                Assert.False(operatorClient.IsReady);
                Assert.False(File.Exists(Path.Combine(files.Path, "backend.json")));
                return true;
            }
            finally
            {
                window.Close();
            }
        }, CancellationToken.None);
    }

    /// <summary>Verifies that the operator dashboard requires successful authentication.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OperatorMustAuthenticateBeforeSeeingDashboard(bool enterThroughRegistration)
    {
        using var ui = HeadlessUnitTestSession.StartNew(typeof(OperatorDesktopFlowTests));
        await ui.Dispatch<bool>(async () =>
        {
            var backend = new TestBackend();
            var home = new OperatorDirectoryView(() => backend, backend);
            var window = Desktop.DesktopHost.CreateServerMainWindow(home);
            Assert.Same(home, window.Content);
            window.Show();
            try
            {
                T Find<T>(string name) where T : Control => home.FindControl<T>(name)!;
                void Click(string name) => Find<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var dashboard = Find<Grid>("Dashboard");
                var login = Find<Border>("LoginPage");
                var error = Find<TextBlock>("AuthError");
                await WaitUntilAsync(() => login.IsVisible && home.IsEnabled);
                Assert.False(dashboard.IsVisible);
                Click("SubmitButton");
                Assert.True(error.IsVisible);
                Assert.Equal(Color.Parse("#F87171"), Assert.IsAssignableFrom<ISolidColorBrush>(error.Foreground).Color);
                Find<TextBox>("EmailBox").Text = "operator@example.test";
                Find<TextBox>("PasswordBox").Text = "invalid";
                Click("SubmitButton");
                Assert.Equal("Rejected credentials.", error.Text);
                Assert.False(dashboard.IsVisible);
                Click("ForgotButton");
                Assert.False(Find<TextBox>("PasswordBox").IsVisible);
                Assert.Equal("operator@example.test", Find<TextBox>("EmailBox").Text);
                backend.RejectRecovery = true;
                Click("SubmitButton");
                Assert.Equal("Try again later.", error.Text);
                Assert.False(Find<TextBox>("PasswordBox").IsVisible);
                backend.RejectRecovery = false;
                Click("SubmitButton");
                Assert.Equal("operator@example.test", backend.RecoveryEmail);
                Assert.True(Find<TextBox>("PasswordBox").IsVisible);
                Assert.Contains("password reset link", Find<TextBlock>("AuthNotice").Text);
                Assert.False(dashboard.IsVisible);
                Click("SwitchButton");
                Find<TextBox>("PasswordBox").Text = "test";
                Find<TextBox>("ConfirmBox").Text = "test";
                Click("SubmitButton");
                Assert.True(Find<TextBlock>("AuthNotice").IsVisible);
                Assert.False(dashboard.IsVisible);
                Assert.False(Find<StackPanel>("ConfirmPanel").IsVisible);
                if (enterThroughRegistration)
                {
                    Click("SwitchButton");
                    Find<TextBox>("ConfirmBox").Text = "valid";
                }
                Find<TextBox>("PasswordBox").Text = "valid";
                Click("SubmitButton");
                Dispatcher.UIThread.RunJobs();
                Assert.True(dashboard.IsVisible);
                Assert.False(login.IsVisible);
                Assert.Empty(Find<TextBox>("PasswordBox").Text!);
                Assert.False(Row().IsLocal);
                var listPanel = Assert.IsType<Border>(dashboard.Children[1]);
                Assert.Equal(dashboard.Bounds.Height / 2, listPanel.Bounds.Y, 1);
                Assert.Equal(dashboard.Bounds.Height / 2, listPanel.Bounds.Height, 1);
                Click("CreateInstanceButton");
                Assert.True(Find<StackPanel>("CreateGamePage").IsVisible);
                Click("CancelGameButton");
                Assert.True(dashboard.IsVisible);
                Click("CreateInstanceButton");
                Find<TextBox>("GameName").Text = "Test island";
                Assert.Equal("60", Find<TextBox>("SnapshotInterval").Text);
                Find<TextBox>("SnapshotInterval").Text = "0";
                Click("SubmitGameButton");
                Assert.Equal("Enter a positive whole number of seconds.", Find<TextBlock>("CreateError").Text);
                Find<TextBox>("SnapshotInterval").Text = "75";
                Find<ComboBox>("GameWorld").SelectedIndex = 1;
                Find<TextBox>("GameCapacity").Text = "0";
                Click("SubmitGameButton");
                Assert.Equal("Enter a positive whole number of players.", Find<TextBlock>("CreateError").Text);
                Find<TextBox>("GameCapacity").Text = "8";
                Click("SubmitGameButton");
                Assert.Equal("Registration rejected.", Find<TextBlock>("CreateError").Text);
                Assert.True(Find<StackPanel>("CreateGamePage").IsVisible);
                backend.AcceptCreation = true;
                Click("SubmitGameButton");
                Assert.True(dashboard.IsVisible);
                DirectoryGame Row() => Assert.IsType<DirectoryGame>(Assert.Single(Find<ItemsControl>("Instances").Items));
                Assert.Equal("Test island", Row().Instance.ServerName);
                Assert.Equal("Published", Row().Status);
                window.Width = window.MinWidth;
                window.Height = window.MinHeight;
                Dispatcher.UIThread.RunJobs();
                home.UpdateLayout();
                var save = Find<ItemsControl>("Instances").GetVisualDescendants().OfType<Button>()
                    .Single(button => button.Content as string == "Save now");
                Assert.True(save.IsEffectivelyVisible);
                var selected = Row();
                Assert.Contains("Running · 1:02:03 uptime", selected.Health);
                backend.Players = 3;
                backend.Timeout = true;
                await home.PollAsync();
                Assert.Same(selected, Row());
                Assert.Equal(3, Row().Instance.CurrentPlayers);
                Assert.Equal("Publication unknown", Row().Status);
                backend.Timeout = false;
                await home.PollAsync();
                Assert.Equal("Published", Row().Status);
                Assert.False(Find<TextBlock>("DirectoryError").IsVisible);
                backend.BlockRead = true;
                var poll = home.PollAsync();
                Assert.False(poll.IsCompleted);
                await home.PollAsync();
                Assert.Equal(1, backend.BlockedReads);
                backend.BlockRead = false;
                Click("RefreshButton");
                await poll;
                await WaitUntilAsync(() => home.IsEnabled);
                Assert.True(backend.ReadCanceled);
                Assert.Same(selected, Row());
                Assert.True(save.IsEffectivelyVisible);
                Assert.True(save.Bounds.Width > 0);
                Assert.True(save.TranslatePoint(new Point(save.Bounds.Width, save.Bounds.Height), window) is { } corner
                    && corner.X <= window.Bounds.Width && corner.Y <= window.Bounds.Height);
                save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.True(backend.Saved);
                backend.Timeout = true;
                Click("RefreshButton");
                Assert.Equal("Publication unknown", Row().Status);
                Assert.True(Row().IsLocal);
                Assert.True(Find<TextBlock>("DirectoryError").IsVisible);
                backend.StorageUnavailable = true;
                Click("RefreshButton");
                Assert.Equal("End game", Row().ActionLabel);
                Assert.Contains("snapshot folder", Find<TextBlock>("DirectoryError").Text);
                backend.StorageUnavailable = false;
                backend.Pending = true;
                Click("RefreshButton");
                Assert.Equal("Retry cleanup", Row().ActionLabel);
                backend.Pending = false;
                backend.Timeout = false;
                backend.HideListing = true;
                Click("RefreshButton");
                Assert.Equal("Unlisted", Row().Status);
                backend.HideListing = false;
                Click("RefreshButton");
                Click("RefreshButton");
                Assert.Single(Find<ItemsControl>("Instances").Items);
                Click("WorldBuilderButton");
                var editor = Assert.IsType<WorldBuilderHostView>(window.Content);
                var builder = Assert.IsType<ClanIronWorldBuilderSession>(editor.DataContext);
                Assert.IsType<WorldBuilderMainMenuViewModel>(builder.CurrentViewModel).BackCommand.Execute(null);
                Assert.Same(home, window.Content);
                Assert.True(dashboard.IsVisible);
                backend.Expired = true;
                Click("RefreshButton");
                Assert.True(login.IsVisible);
                Assert.False(dashboard.IsVisible);
                Assert.True(error.IsVisible);
                Assert.Empty(Find<ItemsControl>("Instances").Items);
                backend.Expired = false;
                Find<TextBox>("EmailBox").Text = "operator@example.test";
                Find<TextBox>("PasswordBox").Text = "valid";
                Click("SubmitButton");
                Assert.True(dashboard.IsVisible);
                Click("CreateInstanceButton");
                Find<TextBox>("GameName").Text = "Expired";
                backend.Expired = true;
                Click("SubmitGameButton");
                Assert.True(login.IsVisible);
                Assert.True(error.IsVisible);
                Assert.False(Find<StackPanel>("CreateGamePage").IsVisible);
                backend.Expired = false;
                backend.ShowInterrupted = true;
                Find<TextBox>("EmailBox").Text = "operator@example.test";
                Find<TextBox>("PasswordBox").Text = "valid";
                Click("SubmitButton");
                Dispatcher.UIThread.RunJobs();
                home.UpdateLayout();
                Find<ItemsControl>("Interrupted").GetVisualDescendants().OfType<Button>()
                    .Single(button => button.Content as string == "Discard…").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var discard = Find<StackPanel>("DiscardPage");
                Assert.True(discard.IsVisible);
                backend.Expired = true;
                discard.GetVisualDescendants().OfType<Button>()
                    .Single(button => button.Content as string == "Discard permanently").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.False(discard.IsVisible);
                Assert.True(login.IsVisible);
                Assert.True(error.IsVisible);
                return true;
            }
            finally { window.Close(); }
        }, CancellationToken.None);
    }

    private static void Click(Control parent, string name)
    {
        parent.FindControl<Button>(name)!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (!condition())
        {
            await Task.Delay(10, timeout.Token);
        }
    }

    /// <summary>Checks confirmation targets the original local game and keeps cleanup independent.</summary>
    [Fact]
    public async Task ConfirmEndTargetsOnlySelectedInstance()
    {
        using var ui = HeadlessUnitTestSession.StartNew(typeof(OperatorDesktopFlowTests));
        await ui.Dispatch<bool>(async () =>
        {
            var first = Guid.NewGuid();
            var other = Guid.NewGuid();
            var backend = new TestBackend { HideListing = true, Hosts =
            [
                new(first, "world", "Island", "localhost", 7777, "tcp", 1, 4, false),
                new(other, "world", "Island", "localhost", 7778, "tcp", 1, 4, false)
            ] };
            var home = new OperatorDirectoryView(() => backend, backend);
            var window = Desktop.DesktopHost.CreateServerMainWindow(home);
            window.Show();
            try
            {
                T Find<T>(string name) where T : Control => home.FindControl<T>(name)!;
                void Click(string name) => Find<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                void Act(Guid id, string label = "End game")
                {
                    Dispatcher.UIThread.RunJobs();
                    home.UpdateLayout();
                    Find<ItemsControl>("Instances").GetVisualDescendants().OfType<Button>()
                        .Single(button => button.Content as string == label && button.DataContext is DirectoryGame row && row.Instance.Id == id)
                        .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
                await WaitUntilAsync(() => Find<Border>("LoginPage").IsVisible && home.IsEnabled);
                Find<TextBox>("EmailBox").Text = "operator@example.test";
                Find<TextBox>("PasswordBox").Text = "valid";
                Click("SubmitButton");
                Act(first);
                Assert.True(Find<StackPanel>("EndGamePage").IsVisible);
                Assert.Contains("Island (localhost:7777)", Find<TextBlock>("EndGameMessage").Text);
                Click("CancelEndGameButton");
                Assert.True(Find<Grid>("Dashboard").IsVisible);
                Assert.Empty(backend.EndRequests);
                Act(first);
                backend.Hosts.Reverse();
                backend.FailCleanup = true;
                Click("ConfirmEndGameButton");
                Assert.True(Find<Grid>("Dashboard").IsVisible);
                Assert.Contains("Cleanup failed", Find<TextBlock>("DirectoryError").Text);
                Assert.Equal(first, Assert.Single(backend.EndRequests));
                backend.FailCleanup = false;
                Act(first, "Retry cleanup");
                Assert.True(Find<Grid>("Dashboard").IsVisible);
                Assert.Equal(other, Assert.Single(backend.Hosts).Id);
                Act(other);
                backend.Hosts.Clear();
                Click("ConfirmEndGameButton");
                Assert.Contains("no longer available", Find<TextBlock>("DirectoryError").Text);
                Assert.Equal(new[] { first, first }, backend.EndRequests);
                var last = Guid.NewGuid();
                var expired = Guid.NewGuid();
                backend.Hosts.Add(new(last, "world", "Last", "localhost", 7779, "tcp", 1, 4, false));
                backend.Hosts.Add(new(expired, "world", "Expired", "localhost", 7780, "tcp", 1, 4, false));
                Click("RefreshButton");
                Act(last);
                Click("ConfirmEndGameButton");
                Click("ConfirmEndGameButton");
                Assert.True(Find<Grid>("Dashboard").IsVisible);
                Assert.Equal(new[] { first, first, last }, backend.EndRequests);
                Assert.Equal(expired, Assert.Single(backend.Hosts).Id);
                var refreshFailure = Guid.NewGuid();
                backend.Hosts.Add(new(refreshFailure, "world", "Refresh test", "localhost", 7781, "tcp", 0, 4, false));
                Click("RefreshButton");
                Act(refreshFailure);
                backend.FailSnapshotListing = true;
                Click("ConfirmEndGameButton");
                Assert.True(Find<Grid>("Dashboard").IsVisible);
                Assert.Contains("Could not refresh", Find<TextBlock>("DirectoryError").Text);
                backend.FailSnapshotListing = false;
                Click("RefreshButton");
                Assert.Equal(expired, Assert.IsType<DirectoryGame>(Assert.Single(Find<ItemsControl>("Instances").Items)).Instance.Id);
                Assert.Equal(new[] { first, first, last, refreshFailure }, backend.EndRequests);
                Act(expired);
                backend.Expired = true;
                Click("ConfirmEndGameButton");
                Assert.True(Find<Border>("LoginPage").IsVisible);
                Assert.False(Find<StackPanel>("EndGamePage").IsVisible);
                return true;
            }
            finally
            {
                window.Close();
            }
        }, CancellationToken.None);
    }

    private sealed class TestBackend : IOperatorBackend, IOperatorSession, IAccountProvider, HawkNet.Core.Server.IGameManagement
    {
        private readonly Guid _gameId = Guid.NewGuid();
        private string _serverName = "Island";

        public bool AcceptCreation { get; set; }
        public List<HawkNet.Core.Server.LocalGame>? Hosts { get; set; }
        public List<Guid> EndRequests { get; } = [];
        public bool FailCleanup { get; set; }
        public bool FailSnapshotListing { get; set; }
        public bool ShowInterrupted { get; set; }
        public bool HasRunningGames => AcceptCreation;
        public bool Timeout { get; set; }
        public bool HideListing { get; set; }
        public bool Pending { get; set; }
        public bool StorageUnavailable { get; set; }
        public int Players { get; set; } = 2;
        public bool BlockRead { get; set; }
        public int BlockedReads { get; private set; }
        public bool ReadCanceled { get; private set; }

        /// <inheritdoc/>
        public Task<IReadOnlyList<HawkNet.Core.Server.LocalGame>> ListLocalAsync(CancellationToken token = default) =>
            Task.FromResult<IReadOnlyList<HawkNet.Core.Server.LocalGame>>(Hosts is not null ? Hosts : AcceptCreation
                ? [new(_gameId, "world", _serverName, "localhost", 7777, "tcp", Players, 4, Pending,
                    Runtime: new TimeSpan(1, 2, 3))]
                : []);

        /// <inheritdoc/>
        public HawkNet.Core.Server.GameCreationOptions GetCreationOptions() => new(["First", "Second"], "First", 4);

        /// <inheritdoc/>
        public Task<Guid> CreateAsync(HawkNet.Core.Server.GameCreationSettings settings, CancellationToken token = default)
        {
            if (Expired)
            {
                throw new OperatorSignInRequiredException();
            }
            Assert.Equal("Second", settings.World);
            Assert.Equal(8, settings.MaxPlayers);
            return CreateAsync(settings.ServerName, settings.SnapshotIntervalSeconds, token);
        }

        /// <summary>Publishes the submitted game when registration is enabled.</summary>
        public Task<Guid> CreateAsync(string serverName, int snapshotIntervalSeconds = 60, CancellationToken token = default)
        {
            if (!AcceptCreation)
            {
                throw new InvalidOperationException("Registration rejected.");
            }
            Assert.Equal(75, snapshotIntervalSeconds);
            _serverName = serverName;
            return Task.FromResult(_gameId);
        }

        /// <summary>Completes the simulated host shutdown.</summary>
        public Task ShutdownAsync() => Task.CompletedTask;

        /// <summary>Reports saved games or simulates a failure during directory refresh.</summary>
        public Task<IReadOnlyList<HawkNet.Core.Server.InterruptedGame>> ListInterruptedAsync(CancellationToken token = default) =>
            FailSnapshotListing
                ? Task.FromException<IReadOnlyList<HawkNet.Core.Server.InterruptedGame>>(new InvalidOperationException("Listing failed."))
                : StorageUnavailable
                ? Task.FromException<IReadOnlyList<HawkNet.Core.Server.InterruptedGame>>(new UnauthorizedAccessException())
                : Task.FromResult<IReadOnlyList<HawkNet.Core.Server.InterruptedGame>>(ShowInterrupted
                    ? [new(Guid.NewGuid(), "Interrupted", DateTimeOffset.UtcNow)] : []);

        /// <inheritdoc/>
        public Task RecoverAsync(Guid instanceId, CancellationToken token = default) => Task.CompletedTask;

        /// <inheritdoc/>
        public Task SaveAsync(Guid instanceId, CancellationToken token = default)
        {
            Saved = instanceId == _gameId;
            return Task.CompletedTask;
        }

        /// <inheritdoc/>
        public Task DiscardAsync(Guid instanceId, CancellationToken token = default) =>
            Expired ? Task.FromException(new OperatorSignInRequiredException()) : Task.CompletedTask;

        /// <inheritdoc/>
        public Task EndAsync(Guid instanceId, CancellationToken token = default)
        {
            if (Expired)
            {
                throw new OperatorSignInRequiredException();
            }
            EndRequests.Add(instanceId);
            if (FailCleanup)
            {
                int index = Hosts!.FindIndex(game => game.Id == instanceId);
                Hosts[index] = Hosts[index] with { CleanupPending = true };
                throw new InvalidOperationException("Cleanup failed");
            }
            Hosts?.RemoveAll(game => game.Id == instanceId);
            return Task.CompletedTask;
        }

        public bool Expired { get; set; }
        public bool RejectRecovery { get; set; }
        public bool Saved { get; private set; }
        public string? RecoveryEmail { get; private set; }
        Task<AccountResult> IAccountProvider.SignInAsync(string email, string password, CancellationToken token)
        {
            return Task.FromResult<AccountResult>(password == "valid"
                ? new AccountResult.Authenticated(this) : new AccountResult.Rejected("Rejected credentials."));
        }

        Task<AccountResult> IAccountProvider.RegisterAsync(string email, string password, CancellationToken token)
        {
            return Task.FromResult<AccountResult>(password == "valid"
                ? new AccountResult.Authenticated(this) : new AccountResult.EmailConfirmationRequired());
        }

        Task<RecoveryRequestResult> IAccountProvider.RequestPasswordResetAsync(string email, CancellationToken token)
        {
            RecoveryEmail = email;
            return Task.FromResult<RecoveryRequestResult>(RejectRecovery
                ? new RecoveryRequestResult.Rejected("Try again later.") : new RecoveryRequestResult.Accepted());
        }

        /// <summary>Simulates registration that requires email confirmation.</summary>
        public Task<IOperatorSession?> RegisterAsync(string email, string password, CancellationToken token) =>
            Task.FromResult<IOperatorSession?>(null);
        /// <summary>Returns a test session for the accepted password.</summary>
        public Task<IOperatorSession> SignInAsync(string email, string password, CancellationToken token) =>
            password == "valid" ? Task.FromResult<IOperatorSession>(this)
                : Task.FromException<IOperatorSession>(new InvalidOperationException("Rejected credentials."));
        /// <summary>Returns the test directory or requests sign-in when the test session has expired.</summary>
        public Task<IReadOnlyList<RunningInstance>> ListRunningInstancesAsync(CancellationToken token) =>
            BlockRead ? WaitForCancellationAsync(token)
                : Timeout ? Task.FromException<IReadOnlyList<RunningInstance>>(new TaskCanceledException())
                : HideListing ? Task.FromResult<IReadOnlyList<RunningInstance>>([])
                : Expired ? Task.FromException<IReadOnlyList<RunningInstance>>(new OperatorSignInRequiredException())
                : Task.FromResult<IReadOnlyList<RunningInstance>>([new(_gameId, "world", _serverName, "localhost", 7777, "tcp", 2, 4)]);
        /// <summary>Completes the test sign-out request.</summary>
        public Task SignOutAsync(CancellationToken token) => Task.CompletedTask;

        /// <summary>Accepts a test instance registration.</summary>
        public Task<ResponseStatus> RegisterInstanceAsync(string worldId, string serverName, string host, int port, string transport, int maxPlayers, CancellationToken token)
            => Task.FromResult(new ResponseStatus(true, string.Empty));

        /// <summary>Accepts a test instance removal.</summary>
        public Task<ResponseStatus> UnregisterInstanceAsync(string worldId, string serverName, string host, int port, string transport, CancellationToken token)
            => Task.FromResult(new ResponseStatus(true, string.Empty));

        /// <summary>Accepts a test instance heartbeat.</summary>
        public Task<ResponseStatus> HeartbeatInstanceAsync(GameInstanceKey instance, int currentPlayers, CancellationToken token)
            => Task.FromResult(new ResponseStatus(true, string.Empty));

        private async Task<IReadOnlyList<RunningInstance>> WaitForCancellationAsync(CancellationToken token)
        {
            BlockedReads++;
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(3), token);
                return [];
            }
            finally
            {
                ReadCanceled = token.IsCancellationRequested;
            }
        }
    }
}
