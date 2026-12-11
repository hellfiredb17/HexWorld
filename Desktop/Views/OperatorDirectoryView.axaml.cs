using System.Net.Mail;
using Avalonia.Controls;
using Avalonia.Interactivity;
using HawkNet.Backend;
using HawkNet.Core.UI;

namespace HawkNet.Desktop.Views;

public sealed partial class OperatorDirectoryView : UserControl
{
    private readonly Func<IOperatorBackend> _createBackend;
    private readonly Operator? _operatorClient;
    private readonly string? _configPath;
    private IOperatorSession? _session;
    private bool _initialized;
    private bool _registering;
    private IViewStagehand _navigation = null!;
    private Task _startup = Task.CompletedTask;

    public event Action? SignedIn;
    public event Action? CreateInstanceRequested;
    public event Action? WorldBuilderRequested;
    public event Action? TileCreatorRequested;
    public event Action? FindLobbyRequested;

    internal IOperatorBackend? SignedInBackend { get; private set; }

    /// <summary>Creates the operator sign-in and instance directory view.</summary>
    public OperatorDirectoryView() : this(new Operator(), Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "HawkNet", "Config", "operator.json"))
    {
    }

    /// <summary>Creates the operator sign-in and instance directory view.</summary>
    public OperatorDirectoryView(Func<IOperatorBackend> createBackend)
    {
        InitializeComponent();
        _createBackend = createBackend;
        BackendActions.IsVisible = false;
        Loaded += OnLoaded;
    }

    internal OperatorDirectoryView(Operator operatorClient, string configPath)
        : this(operatorClient.CreateBackend)
    {
        _operatorClient = operatorClient;
        _configPath = configPath;
        BackendActions.IsVisible = true;
        LoginPage.IsVisible = false;
    }

    private async void OnLoaded(object? sender, RoutedEventArgs args)
    {
        if (!_initialized)
        {
            _initialized = true;
            await _startup;
            if (_operatorClient is { } operatorClient)
            {
                await RunAsync(async () =>
                {
                    ResponseStatus status = await operatorClient.ConfigureFromFileAsync(_configPath!);
                    if (!status.Success)
                    {
                        SubmitButton.IsEnabled = false;
                        throw new InvalidDataException(status.ErrorMessage);
                    }

                    if (!operatorClient.IsReady)
                    {
                        await ShowBackendSetupAsync();
                        return;
                    }

                });
            }
        }

        if (_session is not null)
        {
            await RunAsync(LoadRowsAsync);
        }
        else if (LoginPage.IsVisible)
        {
            EmailBox.Focus();
        }
    }

    private void SetForm(bool registering)
    {
        _registering = registering;
        FormTitle.Text = registering ? "Create operator account" : "Operator sign-in";
        SubmitButton.Content = registering ? "Create account" : "Sign in";
        SwitchButton.Content = registering ? "Back to sign-in" : "Create account";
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

    private void SwitchFormClicked(object? sender, RoutedEventArgs args) => SetForm(!_registering);

    private async void SubmitClicked(object? sender, RoutedEventArgs args)
    {
        string email = EmailBox.Text?.Trim() ?? "";
        string password = PasswordBox.Text ?? "";
        bool passwordsMatch = password == ConfirmBox.Text;
        ClearPasswords();
        SetMessage(AuthNotice, null);
        if (!MailAddress.TryCreate(email, out var address) || address.Address != email || password.Length == 0)
        {
            SetMessage(AuthError, "Enter a valid email address and a password.");
            return;
        }
        if (_registering && !passwordsMatch)
        {
            SetMessage(AuthError, "The passwords do not match.");
            return;
        }

        await RunAsync(async () =>
        {
            var backend = _createBackend();
            _session = _registering
                ? await backend.RegisterAsync(email, password, CancellationToken.None)
                : await backend.SignInAsync(email, password, CancellationToken.None);
            if (_session is null)
            {
                SetForm(false);
                SetMessage(AuthNotice, "Check your email for a confirmation link, then sign in.");
                return;
            }
            EmailBox.Text = string.Empty;
            SignedInBackend = backend;
            await _navigation.DispatchAsync("Authenticated");
            await LoadRowsAsync();
        });
        if (_session is not null)
        {
            SignedIn?.Invoke();
        }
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

    internal void AttachNavigation(IViewStagehand navigation, Task startup)
    {
        _navigation = navigation;
        _startup = startup;
    }

    internal Control ResolveView(string viewId)
    {
        return viewId switch
        {
            "SignIn" => LoginPage,
            "Directory" => Dashboard,
            "BackendSetup" => CreateBackendSetup(),
            _ => throw new InvalidDataException($"Unknown desktop view '{viewId}'.")
        };
    }

    private Control CreateBackendSetup()
    {
        var setup = new OperatorBackendSetupView(_operatorClient!, _configPath!);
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
        SetForm(false);
        EmailBox.Focus();
    }

    private async Task LoadRowsAsync()
    {
        DirectoryStatus.Text = "Loading instances…";
        Instances.ItemsSource = null;
        var rows = await _session!.ListRunningInstancesAsync(CancellationToken.None);
        Instances.ItemsSource = rows;
        DirectoryStatus.Text = rows.Count == 0 ? "You have no running instances." : string.Empty;
    }

    private async Task ReturnToSignInAsync()
    {
        _session = null;
        SignedInBackend = null;
        Instances.ItemsSource = null;
        DirectoryStatus.Text = string.Empty;
        SetMessage(DirectoryError, null);
        SetForm(false);
        if (Dashboard.IsVisible)
        {
            await _navigation.DispatchAsync("SignedOut");
        }
    }

    private async void SignOutClicked(object? sender, RoutedEventArgs args)
    {
        var session = _session!;
        await ReturnToSignInAsync();
        await RunAsync(() => session.SignOutAsync(CancellationToken.None));
    }

    private async Task RunAsync(Func<Task> operation)
    {
        IsEnabled = false;
        SetMessage(AuthError, null);
        SetMessage(DirectoryError, null);
        try { await operation(); }
        catch (OperatorSignInRequiredException ex)
        {
            await ReturnToSignInAsync();
            SetMessage(AuthError, ex.Message);
        }
        catch (Exception ex)
        {
            DirectoryStatus.Text = string.Empty;
            SetMessage(_session is null ? AuthError : DirectoryError, ex switch
            {
                InvalidOperationException or InvalidDataException => ex.Message,
                HttpRequestException { StatusCode: { } code } => $"Backend request failed (HTTP {(int)code}).",
                HttpRequestException or OperationCanceledException => "Could not reach the backend. Try again.",
                _ => "Check the backend configuration and try again."
            });
        }
        finally { IsEnabled = true; }
    }

    private async void RefreshClicked(object? sender, RoutedEventArgs args) => await RunAsync(LoadRowsAsync);
    private void CreateInstanceClicked(object? sender, RoutedEventArgs args) => CreateInstanceRequested?.Invoke();
    private void WorldBuilderClicked(object? sender, RoutedEventArgs args) => WorldBuilderRequested?.Invoke();
    private void TileCreatorClicked(object? sender, RoutedEventArgs args) => TileCreatorRequested?.Invoke();
    private void FindLobbyClicked(object? sender, RoutedEventArgs args) => FindLobbyRequested?.Invoke();
}
