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

public sealed class OperatorDesktopFlowTests
{
    /// <summary>Creates the headless Avalonia application used by the operator flow test.</summary>
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UseHeadless(new());

    /// <summary>Verifies that the operator dashboard requires successful authentication.</summary>
    [Fact]
    public async Task OperatorMustAuthenticateBeforeSeeingDashboard()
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
                Click("SwitchButton");
                Find<TextBox>("PasswordBox").Text = "test";
                Find<TextBox>("ConfirmBox").Text = "test";
                Click("SubmitButton");
                Assert.True(Find<TextBlock>("AuthNotice").IsVisible);
                Assert.False(dashboard.IsVisible);
                Assert.False(Find<StackPanel>("ConfirmPanel").IsVisible);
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

    private sealed class TestBackend : IOperatorBackend, IOperatorSession
    {
        public bool Expired { get; set; }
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
