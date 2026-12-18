using System.Net.Mail;
using System.Collections.ObjectModel;
using Avalonia.Threading;
using HawkNet.CoreUx.Common.Infrastructure;
using HawkNet.Core.Server;
using HawkNet.Desktop.Services;
using Avalonia.Controls;
using Avalonia.Interactivity;
using HawkNet.Backend;
using HawkNet.Core.UI;
using HawkNet.Desktop.UI;

namespace HawkNet.Desktop.Views;

public sealed class DirectoryGame : ObservableObject
{
    public RunningInstance Instance { get; private set; }
    public string Status { get; private set; }
    public bool IsLocal { get; private set; }
    public bool CleanupPending { get; private set; }
    public string ActionLabel { get; private set; }
    public bool CanSave { get; private set; }
    public string? SaveStatus { get; private set; }
    public string? Health { get; private set; }

    internal DirectoryGame(RunningInstance instance, string status, bool local, string actionLabel,
        bool canSave = false, string? saveStatus = null, string? health = null, bool cleanupPending = false)
    {
        Instance = instance;
        Status = status;
        IsLocal = local;
        ActionLabel = actionLabel;
        CanSave = canSave;
        CleanupPending = cleanupPending;
        SaveStatus = saveStatus;
        Health = health;
    }

    internal void Update(DirectoryGame row)
    {
        Instance = row.Instance;
        Status = row.Status;
        IsLocal = row.IsLocal;
        ActionLabel = row.ActionLabel;
        CanSave = row.CanSave;
        CleanupPending = row.CleanupPending;
        SaveStatus = row.SaveStatus;
        Health = row.Health;
        OnPropertyChanged(string.Empty);
    }
}

public sealed partial class OperatorDirectoryView : UserControl
{
    private readonly Operator? _operatorClient;
    private readonly string? _configPath;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly ObservableCollection<DirectoryGame> _rows = new();
    private readonly DispatcherTimer _monitor = new() { Interval = TimeSpan.FromSeconds(10) };
    private CancellationTokenSource? _poll;
    private Task _pollTask = Task.CompletedTask;
    private string? _lastWarning;
    private bool _initialized;
    private string _route = "SignIn";
    private IViewStagehand _navigation = null!;
    private string? _startupError;

    private string? _startupTool;
    private string _entryPoint = "Startup";

    internal IGameManagement GameManagement { get; }
    internal IReadOnlyDictionary<string, ViewActionHandler> Handlers => new Dictionary<string, ViewActionHandler>(AccountFlow.Handlers)
    {
        ["CheckBackendReadiness"] = CheckBackendReadinessAsync,
        ["RegisterGame"] = RegisterGameAsync,
        ["RecoverHostedGame"] = RecoverHostedGameAsync,
        ["SaveSnapshot"] = SaveSnapshotAsync,
        ["DiscardSnapshot"] = DiscardSnapshotAsync,
        ["EndHostedGame"] = (payload, token) => EndHostedGameAsync(payload, false, token),
        ["RetryCleanup"] = (payload, token) => EndHostedGameAsync(payload, true, token),
        ["RefreshDirectory"] = RefreshDirectoryAsync
    };

    internal DesktopAccountFlow AccountFlow { get; }

    /// <summary>Creates the operator sign-in and instance directory view.</summary>
    public OperatorDirectoryView() : this(new Operator(), Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "HawkNet", "Config", "operator.json"))
    {
    }

    /// <summary>Creates the operator sign-in and instance directory view.</summary>
    public OperatorDirectoryView(Func<IOperatorBackend> createBackend, IGameManagement? gameManagement = null)
    {
        InitializeComponent();
        AccountFlow = new DesktopAccountFlow(() =>
        {
            var backend = createBackend();
            return (backend, backend as IAccountProvider ?? new LegacyAccountProvider(backend));
        });
        GameManagement = gameManagement ?? new DesktopGameManagement(() => AccountFlow.Session);
        BackendActions.IsVisible = false;
        Loaded += OnLoaded;
        if (gameManagement is null)
        {
            var profile = Path.Combine(AppContext.BaseDirectory, "Config", "game-server.json");
            try
            {
                _monitor.Interval = TimeSpan.FromSeconds(ServerConfiguration.Load(profile).Server.DirectoryRefreshSeconds);
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException)
            {
                System.Diagnostics.Trace.TraceWarning("Using default directory refresh interval. {0}", ex.Message);
            }
        }
        _monitor.Tick += OnMonitorTick;
        Unloaded += (_, _) => StopMonitoring();
    }

    internal OperatorDirectoryView(Operator operatorClient, string configPath)
        : this(operatorClient.CreateBackend)
    {
        AccountFlow = new DesktopAccountFlow(() =>
        {
            var accounts = operatorClient.CreateAccountProvider(out var backend);
            return (backend, accounts);
        });
        _operatorClient = operatorClient;
        _configPath = configPath;
        BackendActions.IsVisible = true;
        LoginPage.IsVisible = false;
    }

    private async void OnLoaded(object? sender, RoutedEventArgs args)
    {
        _monitor.Start();
        if (!_initialized)
        {
            _initialized = true;
            await RunAsync(async () =>
            {
                await _navigation.StartAsync(_entryPoint, _lifetime.Token);
                await _navigation.DispatchAsync("CheckBackend", _lifetime.Token);
            });
        }

        if (AccountFlow.Session is not null)
        {
            await RunAsync(() => _navigation.DispatchAsync("Enter", _lifetime.Token));
        }
        else if (LoginPage.IsVisible)
        {
            EmailBox.Focus();
        }
    }

    private async Task<ViewActionResult> CheckBackendReadinessAsync(object? payload, CancellationToken token)
    {
        if (_operatorClient is null)
        {
            return new("Ready");
        }

        ResponseStatus status = await _operatorClient.ConfigureFromFileAsync(_configPath!, token);
        token.ThrowIfCancellationRequested();
        _startupError = status.Success ? null : status.ErrorMessage;
        return new(status.Success && _operatorClient.IsReady ? "Ready" : "SetupRequired");
    }

    private void SetForm(string route)
    {
        _route = route;
        bool registering = route == "Register";
        bool recovering = route == "ForgotPassword";
        FormTitle.Text = registering ? "Create operator account" : recovering ? "Forgot password" : "Operator sign-in";
        SubmitButton.Content = registering ? "Create account" : recovering ? "Send reset email" : "Sign in";
        SwitchButton.Content = route == "SignIn" ? "Create account" : "Back to sign-in";
        ForgotButton.IsVisible = route == "SignIn";
        PasswordBox.IsVisible = PasswordLabel.IsVisible = !recovering;
        BackendActions.IsVisible = route == "SignIn" && _operatorClient != null && !GameManagement.HasRunningGames;
        ConfirmPanel.IsVisible = registering;
        ClearPasswords();
        SetMessage(AuthError, null);
        SetMessage(AuthNotice, null);
    }

    private static void SetMessage(TextBlock block, string? message)
    {
        block.Text = message;
        block.IsVisible = !string.IsNullOrEmpty(message);
    }

    private void ClearPasswords()
    {
        PasswordBox.Text = string.Empty;
        ConfirmBox.Text = string.Empty;
    }

    private async void SwitchFormClicked(object? sender, RoutedEventArgs args) => await _navigation.DispatchAsync("SwitchForm");

    private async void ForgotClicked(object? sender, RoutedEventArgs args) => await _navigation.DispatchAsync("ForgotPassword");

    private async void SubmitClicked(object? sender, RoutedEventArgs args)
    {
        string email = EmailBox.Text?.Trim() ?? "";
        string password = PasswordBox.Text ?? "";
        bool passwordsMatch = password == ConfirmBox.Text;
        ClearPasswords();
        SetMessage(AuthNotice, null);
        if (!MailAddress.TryCreate(email, out var address) || address.Address != email || (_route != "ForgotPassword" && password.Length == 0))
        {
            SetMessage(AuthError, _route == "ForgotPassword" ? "Enter a valid email address." : "Enter a valid email address and a password.");
            return;
        }
        if (_route == "Register" && !passwordsMatch)
        {
            SetMessage(AuthError, "The passwords do not match.");
            return;
        }

        await RunAsync(async () =>
        {
            await _navigation.DispatchAsync("Submit", new AccountInput(email, password), _lifetime.Token);
            SetMessage(AuthError, AccountFlow.Error);
            SetMessage(AuthNotice, AccountFlow.Notice);
            if (AccountFlow.Session != null)
            {
                EmailBox.Text = string.Empty;
                await _navigation.DispatchAsync("Enter", _lifetime.Token);
                if (_startupTool is string shortcut)
                {
                    _startupTool = null;
                    await _navigation.DispatchAsync(shortcut, _lifetime.Token);
                }
            }
        });
    }

    private async void EditBackendClicked(object? sender, RoutedEventArgs args)
    {
        await ShowBackendSetupAsync();
    }

    private async void RemoveBackendClicked(object? sender, RoutedEventArgs args)
    {
        await RunAsync(async () =>
        {
            ResponseStatus status = await _operatorClient!.RemoveBackendAsync(_configPath!);
            if (!status.Success)
            {
                throw new InvalidDataException(status.ErrorMessage);
            }

            await ShowBackendSetupAsync();
        });
    }

    internal void AttachNavigation(IViewStagehand navigation, string? startupTool, string entryPoint)
    {
        _navigation = navigation;
        _startupTool = startupTool;
        _entryPoint = entryPoint;
    }

    internal void CancelAccountOperations()
    {
        StopMonitoring();
        _lifetime.Cancel();
    }

    private void StopMonitoring()
    {
        _monitor.Stop();
        _poll?.Cancel();
    }

    private async void OnMonitorTick(object? sender, EventArgs args) => await PollAsync();

    internal async Task PollAsync()
    {
        if (!_monitor.IsEnabled || _poll is not null || !IsEnabled || !Dashboard.IsVisible || AccountFlow.Session is null)
        {
            return;
        }
        using var poll = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _poll = poll;
        try
        {
            _pollTask = _navigation.DispatchAsync("Refresh", poll.Token);
            await _pollTask;
        }
        catch (Exception) when (poll.IsCancellationRequested)
        {
            // The foreground action or window shutdown now owns the view.
        }
        catch (OperatorSignInRequiredException ex)
        {
            await ReturnToSignInAsync();
            SetMessage(AuthError, ex.Message);
        }
        catch (Exception ex)
        {
            SetMessage(DirectoryError, ex.Message);
        }
        finally
        {
            _poll = null;
        }
    }

    internal Control ResolveView(string viewId)
    {
        if (viewId is "SignIn" or "Register" or "ForgotPassword")
        {
            SetForm(viewId);
            return LoginPage;
        }

        return viewId switch
        {
            "Directory" => Dashboard,
            "ConfirmDiscard" => DiscardPage,
            "ConfirmEndGame" => EndGamePage,
            "CreateGame" => PrepareCreationForm(),
            "Loading" => LoadingPage,
            "BackendSetup" or "StartupSetup" => CreateBackendSetup(),
            _ => throw new InvalidDataException($"Unknown desktop view '{viewId}'.")
        };
    }

    private Control PrepareCreationForm()
    {
        var options = GameManagement.GetCreationOptions();
        GameWorld.ItemsSource = options.Worlds;
        GameWorld.SelectedItem = options.DefaultWorld;
        GameCapacity.Text = options.MaxPlayers.ToString();
        GameName.Text = string.Empty;
        SnapshotInterval.Text = "60";
        SetMessage(CreateError, null);
        return CreateGamePage;
    }

    private Control CreateBackendSetup()
    {
        var setup = new OperatorBackendSetupView(_operatorClient!, _configPath!);
        if (_startupError != null)
        {
            setup.ShowError(_startupError);
            _startupError = null;
        }

        setup.Closed += CloseBackendSetup;
        BackendSetup.Content = setup;
        return BackendSetup;
    }

    private Task ShowBackendSetupAsync()
    {
        ClearPasswords();
        return _navigation.DispatchAsync("ConfigureBackend");
    }

    private async void CloseBackendSetup()
    {
        await _navigation.DispatchAsync("Done");
        if (BackendSetup.Content is OperatorBackendSetupView setup)
        {
            setup.Closed -= CloseBackendSetup;
        }
        BackendSetup.Content = null;
        SubmitButton.IsEnabled = _operatorClient!.IsReady;
        SetForm("SignIn");
        EmailBox.Focus();
    }

    private async Task LoadRowsAsync(CancellationToken? cancellation = null)
    {
        var token = cancellation ?? _lifetime.Token;
        var local = await GameManagement.ListLocalAsync(token);
        var warnings = new List<string>();
        IReadOnlyList<InterruptedGame> interrupted = [];
        try
        {
            interrupted = _poll is not null && Interrupted.ItemsSource is IReadOnlyList<InterruptedGame> cached
                ? cached : await GameManagement.ListInterruptedAsync(token);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            warnings.Add("Could not read saved games. Check access to the snapshot folder.");
        }
        token.ThrowIfCancellationRequested();
        IReadOnlyList<RunningInstance>? published = null;
        try
        {
            published = await AccountFlow.Session!.ListRunningInstancesAsync(token);
        }
        catch (Exception ex) when (!token.IsCancellationRequested && ex is not OperatorSignInRequiredException)
        {
            warnings.Add("Directory unavailable. Showing local games only. Refresh to check publication.");
        }
        token.ThrowIfCancellationRequested();
        if (Interrupted.ItemsSource is not IEnumerable<InterruptedGame> previous || !previous.SequenceEqual(interrupted))
        {
            Interrupted.ItemsSource = interrupted;
        }
        if (_poll is null || !DirectoryError.IsVisible || DirectoryError.Text == _lastWarning)
        {
            _lastWarning = string.Join(" ", warnings);
            SetMessage(DirectoryError, _lastWarning);
        }
        var remote = (published ?? []).DistinctBy(row => row.Id).ToDictionary(row => row.Id);
        var rows = new List<DirectoryGame>();
        foreach (var game in local)
        {
            bool listed = remote.Remove(game.Id);
            var instance = new RunningInstance(game.Id, game.WorldId, game.ServerName, game.Host,
                game.Port, game.Transport, game.CurrentPlayers, game.MaxPlayers);
            string status = game.Publication switch
            {
                GamePublicationStatus.Delayed => "Publication delayed",
                GamePublicationStatus.Failed => "Publication failed",
                GamePublicationStatus.AuthenticationRequired => "Authentication required",
                _ => published is null ? "Publication unknown" : listed ? "Published" : "Unlisted"
            };
            rows.Add(game.CleanupPending
                ? new(instance, "Stopped · cleanup pending", true, "Retry cleanup", cleanupPending: true)
                : new(instance, status, true, "End game", true,
                    $"Last save {game.LastSavedAt?.ToLocalTime():g} {game.SaveError}".Trim(),
                    $"{game.Lifecycle} · {(long)game.Runtime.TotalHours}:{game.Runtime:mm\\:ss} uptime{CapacityDetails(game.Capacity)}"));
        }
        foreach (var game in interrupted)
        {
            remote.Remove(game.Id);
        }
        rows.AddRange(remote.Values.Select(row => new DirectoryGame(row, "Hosted elsewhere", false, "")));
        Instances.ItemsSource = _rows;
        var existing = _rows.ToDictionary(row => row.Instance.Id);
        foreach (var row in rows)
        {
            if (existing.Remove(row.Instance.Id, out var current))
            {
                current.Update(row);
            }
            else
            {
                _rows.Add(row);
            }
        }
        foreach (var removed in existing.Values)
        {
            _rows.Remove(removed);
        }
        DirectoryStatus.Text = interrupted.Count == 0 && rows.Count == 0 ? "You have no running instances." : string.Empty;
    }

    private static string CapacityDetails(GameCapacity? capacity)
    {
        if (capacity is null)
        {
            return string.Empty;
        }
        return $"\nConnections {capacity.Connections}/{capacity.MaxConnections} · Reserved {capacity.ReservedSlots} · Waiting {capacity.WaitingPlayers}" +
            $"\nRegistered {capacity.RegisteredPlayers?.ToString() ?? "unknown"} · Open spawns {capacity.OpenSpawns}/{capacity.TotalSpawns} · Nearby open {capacity.OpenNearby}";
    }

    private async Task ReturnToSignInAsync()
    {
        AccountFlow.ClearSession(GameManagement.HasRunningGames);
        _rows.Clear();
        Interrupted.ItemsSource = null;
        Instances.ItemsSource = null;
        DirectoryStatus.Text = string.Empty;
        SetMessage(DirectoryError, null);
        SetForm("SignIn");
        if (Dashboard.IsVisible || CreateGamePage.IsVisible || DiscardPage.IsVisible || EndGamePage.IsVisible)
        {
            await _navigation.DispatchAsync("SignedOut");
            await _navigation.ClearStackExceptTopAsync();
        }
    }

    private async void SignOutClicked(object? sender, RoutedEventArgs args)
    {
        if (HostingPreventsNavigation())
        {
            return;
        }
        await RunAsync(async () =>
        {
            var session = AccountFlow.Session!;
            await ReturnToSignInAsync();
            await session.SignOutAsync(CancellationToken.None);
        });
    }

    private async Task RunAsync(Func<Task> operation)
    {
        IsEnabled = false;
        SetMessage(AuthError, null);
        SetMessage(DirectoryError, null);
        try
        {
            if (_poll is not null)
            {
                _poll.Cancel();
                await _pollTask.ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
            }
            await operation();
        }
        catch (OperatorSignInRequiredException ex)
        {
            await ReturnToSignInAsync();
            SetMessage(AuthError, ex.Message);
        }
        catch (Exception ex)
        {
            DirectoryStatus.Text = string.Empty;
            SetMessage(AccountFlow.Session is null ? AuthError : DirectoryError, ex switch
            {
                InvalidOperationException or InvalidDataException => ex.Message,
                HttpRequestException { StatusCode: { } code } => $"Backend request failed (HTTP {(int)code}).",
                HttpRequestException or OperationCanceledException => "Could not reach the backend. Try again.",
                _ => "Check the backend configuration and try again."
            });
        }
        finally { IsEnabled = true; }
    }

    private bool HostingPreventsNavigation()
    {
        if (GameManagement.HasRunningGames)
        {
            SetMessage(DirectoryError, "End your running games first, or close Desktop to save them for recovery.");
            return true;
        }
        return false;
    }

    private async Task<ViewActionResult> RefreshDirectoryAsync(object? payload, CancellationToken token)
    {
        await LoadRowsAsync(token);
        return new("Loaded");
    }

    private async Task<ViewActionResult> SaveSnapshotAsync(object? payload, CancellationToken token)
    {
        try
        {
            await GameManagement.SaveAsync((Guid)payload!, token);
        }
        finally
        {
            if (!token.IsCancellationRequested)
            {
                await LoadRowsAsync();
            }
        }
        return new("Saved");
    }

    private async void SaveClicked(object? sender, RoutedEventArgs args)
    {
        if (sender is Button { DataContext: DirectoryGame { CanSave: true } game })
        {
            await RunAsync(() => _navigation.DispatchAsync("SaveGame", game.Instance.Id, _lifetime.Token));
        }
    }

    private async void DiscardClicked(object? sender, RoutedEventArgs args)
    {
        if (sender is Button { DataContext: InterruptedGame game })
        {
            DiscardPage.Tag = game.Id;
            DiscardMessage.Text = $"Delete all snapshots for {game.ServerName}? This cannot be undone.";
            DiscardError.Text = null;
            await RunAsync(() => _navigation.DispatchAsync("DiscardGame", _lifetime.Token));
        }
    }

    private async void CancelDiscardClicked(object? sender, RoutedEventArgs args) =>
        await RunAsync(() => _navigation.DispatchAsync("Cancel", _lifetime.Token));

    private async void ConfirmDiscardClicked(object? sender, RoutedEventArgs args)
    {
        await RunAsync(async () =>
        {
            await _navigation.DispatchAsync("Confirm", DiscardPage.Tag, _lifetime.Token);
            await _navigation.DispatchAsync("Refresh", _lifetime.Token);
        });
        DiscardError.Text = DirectoryError.Text;
    }

    private async Task<ViewActionResult> DiscardSnapshotAsync(object? payload, CancellationToken token)
    {
        await GameManagement.DiscardAsync((Guid)payload!, token);
        return new("Discarded");
    }

    private async Task<ViewActionResult> RecoverHostedGameAsync(object? payload, CancellationToken token)
    {
        await GameManagement.RecoverAsync((Guid)payload!, token);
        await LoadRowsAsync();
        return new("Recovered");
    }

    private async void RecoverClicked(object? sender, RoutedEventArgs args)
    {
        if (sender is Button { DataContext: InterruptedGame row })
        {
            await RunAsync(() => _navigation.DispatchAsync("RecoverGame", row.Id, _lifetime.Token));
        }
    }

    private async Task<ViewActionResult> EndHostedGameAsync(object? payload, bool cleanup, CancellationToken token)
    {
        string? error = null;
        try
        {
            var id = (Guid)payload!;
            var local = await GameManagement.ListLocalAsync(token);
            if (!local.Any(game => game.Id == id && game.CleanupPending == cleanup))
            {
                throw new InvalidOperationException("This game is no longer available for that action.");
            }
            await GameManagement.EndAsync(id, token);
        }
        catch (Exception ex) when (!token.IsCancellationRequested && ex is not OperatorSignInRequiredException)
        {
            error = ex is InvalidOperationException ? ex.Message : "Could not complete the game action. Check the directory and retry.";
        }
        try
        {
            await LoadRowsAsync(token);
        }
        catch (Exception ex) when (!token.IsCancellationRequested && ex is not OperatorSignInRequiredException)
        {
            error = $"{error} Could not refresh the game list. Select Refresh to try again.".Trim();
        }
        if (error is not null)
        {
            SetMessage(DirectoryError, error);
            return new("Failed");
        }
        return new("Ended");
    }

    private async void EndGameClicked(object? sender, RoutedEventArgs args)
    {
        if (IsEnabled && Dashboard.IsVisible && sender is Button { DataContext: DirectoryGame { IsLocal: true } row })
        {
            var game = row.Instance;
            if (row.CleanupPending)
            {
                await RunAsync(() => _navigation.DispatchAsync("RetryCleanup", game.Id, _lifetime.Token));
                return;
            }
            EndGamePage.Tag = game.Id;
            EndGameMessage.Text = $"{game.ServerName} ({game.Host}:{game.Port})";
            await RunAsync(() => _navigation.DispatchAsync("EndGame", _lifetime.Token));
        }
    }

    private async void EndDecisionClicked(object? sender, RoutedEventArgs args)
    {
        if (!IsEnabled || !EndGamePage.IsVisible)
        {
            return;
        }
        if (sender == CancelEndGameButton)
        {
            EndGamePage.Tag = null;
            await RunAsync(() => _navigation.DispatchAsync("Cancel", _lifetime.Token));
        }
        else if (sender == ConfirmEndGameButton && EndGamePage.Tag is Guid id)
        {
            EndGamePage.Tag = null;
            await RunAsync(() => _navigation.DispatchAsync("Confirm", id, _lifetime.Token));
        }
    }

    private async Task<ViewActionResult> RegisterGameAsync(object? payload, CancellationToken token)
    {
        try
        {
            if (!int.TryParse(SnapshotInterval.Text, out int interval) || interval <= 0)
            {
                SetMessage(CreateError, "Enter a positive whole number of seconds.");
                return new("Failed");
            }
            if (GameWorld.SelectedItem is not string world || string.IsNullOrWhiteSpace(GameName.Text))
            {
                SetMessage(CreateError, "Enter a game name and select a world.");
                return new("Failed");
            }
            if (!int.TryParse(GameCapacity.Text, out int capacity) || capacity <= 0)
            {
                SetMessage(CreateError, "Enter a positive whole number of players.");
                return new("Failed");
            }
            await GameManagement.CreateAsync(new GameCreationSettings(GameName.Text.Trim(), world, capacity, interval), token);
            return new("Registered");
        }
        catch (Exception ex) when (!token.IsCancellationRequested && ex is not OperatorSignInRequiredException)
        {
            SetMessage(CreateError, ex.Message);
            return new("Failed");
        }
    }

    private async void RefreshClicked(object? sender, RoutedEventArgs args) =>
        await RunAsync(() => _navigation.DispatchAsync("Refresh", _lifetime.Token));

    private async void CreateInstanceClicked(object? sender, RoutedEventArgs args)
    {
        await RunAsync(() => _navigation.DispatchAsync("CreateGame", _lifetime.Token));
    }

    private async void CancelGameClicked(object? sender, RoutedEventArgs args) =>
        await RunAsync(() => _navigation.DispatchAsync("Cancel", _lifetime.Token));

    private async void SubmitGameClicked(object? sender, RoutedEventArgs args)
    {
        await RunAsync(async () =>
        {
            await _navigation.DispatchAsync("Submit", _lifetime.Token);
            if (Dashboard.IsVisible)
            {
                await _navigation.DispatchAsync("Enter", _lifetime.Token);
            }
        });
    }

    internal async void ReturnFromTool() =>
        await RunAsync(() => _navigation.DispatchAsync("Back", _lifetime.Token));

    private async void WorldBuilderClicked(object? sender, RoutedEventArgs args) =>
        await RunAsync(() => _navigation.DispatchAsync("WorldBuilder", _lifetime.Token));

    private async void TileCreatorClicked(object? sender, RoutedEventArgs args) =>
        await RunAsync(() => _navigation.DispatchAsync("TileCreator", _lifetime.Token));

    private async void FindLobbyClicked(object? sender, RoutedEventArgs args)
    {
        if (!HostingPreventsNavigation())
        {
            await RunAsync(() => _navigation.DispatchAsync("FindLobby", _lifetime.Token));
        }
    }
}
