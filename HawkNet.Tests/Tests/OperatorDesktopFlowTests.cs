using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using HawkNet.Backend;
using HawkNet.CoreUx;
using HawkNet.CoreUx.Server.ViewModels;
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
            var window = Desktop.Program.CreateServerMainWindow(home);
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
        await ui.Dispatch(() =>
        {
            var backend = new TestBackend();
            var home = new OperatorDirectoryView(() => backend);
            var window = Desktop.Program.CreateServerMainWindow(home);
            var shell = Assert.IsType<MainViewModel>(window.DataContext);
            Assert.Same(home, shell.CurrentViewModel);
            window.Show();
            try
            {
                T Find<T>(string name) where T : Control => home.FindControl<T>(name)!;
                void Click(string name) => Find<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var dashboard = Find<Grid>("Dashboard");
                var login = Find<Border>("LoginPage");
                var error = Find<TextBlock>("AuthError");
                Assert.True(login.IsVisible);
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
                Assert.Single(Find<ItemsControl>("Instances").Items);
                var listPanel = Assert.IsType<Border>(dashboard.Children[1]);
                Assert.Equal(dashboard.Bounds.Height / 2, listPanel.Bounds.Y, 1);
                Assert.Equal(dashboard.Bounds.Height / 2, listPanel.Bounds.Height, 1);
                Click("CreateInstanceButton");
                Assert.Same(shell.ServerSettings, shell.CurrentViewModel);
                shell.ServerSettings.BackCommand.Execute(null);
                Assert.Same(home, shell.CurrentViewModel);
                Click("WorldBuilderButton");
                var editor = Assert.IsType<WorldBuilderHostView>(shell.CurrentViewModel);
                var builder = Assert.IsType<ClanIronWorldBuilderSession>(editor.DataContext);
                Assert.IsType<WorldBuilderMainMenuViewModel>(builder.CurrentViewModel).BackCommand.Execute(null);
                Assert.Same(home, shell.CurrentViewModel);
                Assert.True(dashboard.IsVisible);
                backend.Expired = true;
                Click("RefreshButton");
                Assert.True(login.IsVisible);
                Assert.False(dashboard.IsVisible);
                Assert.True(error.IsVisible);
                Assert.Empty(Find<ItemsControl>("Instances").Items);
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

    private sealed class TestBackend : IOperatorBackend, IOperatorSession, IAccountProvider
    {
        public bool Expired { get; set; }
        public bool RejectRecovery { get; set; }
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
            Expired ? Task.FromException<IReadOnlyList<RunningInstance>>(new OperatorSignInRequiredException())
                : Task.FromResult<IReadOnlyList<RunningInstance>>([new(Guid.NewGuid(), "world", "Island", "localhost", 7777, "tcp", 2, 4)]);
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
    }
}
