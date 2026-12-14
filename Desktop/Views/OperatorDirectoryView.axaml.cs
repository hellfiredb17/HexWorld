using System.Net.Mail;
using Avalonia.Controls;
using Avalonia.Interactivity;
using HawkNet.Backend;
using HawkNet.Core.UI;
using HawkNet.Desktop.UI;

namespace HawkNet.Desktop.Views;

public sealed partial class OperatorDirectoryView : UserControl
{
    private readonly Operator? _operatorClient;
    private readonly string? _configPath;
    private readonly CancellationTokenSource _lifetime = new();
    private bool _initialized;
    private string _route = "SignIn";
    private IViewStagehand _navigation = null!;
    private Task _startup = Task.CompletedTask;

    public event Action? SignedIn;
    public event Action? CreateInstanceRequested;
    public event Action? WorldBuilderRequested;
    public event Action? TileCreatorRequested;
    public event Action? FindLobbyRequested;

    internal DesktopAccountFlow AccountFlow { get; }
    internal IOperatorBackend? SignedInBackend => AccountFlow.Backend;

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
        AccountFlow = new DesktopAccountFlow(() =>
        {
            var backend = createBackend();
            return (backend, backend as IAccountProvider ?? new LegacyAccountProvider(backend));
        });
        BackendActions.IsVisible = false;
        Loaded += OnLoaded;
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

        if (AccountFlow.Session is not null)
        {
            await RunAsync(LoadRowsAsync);
        }
        else if (LoginPage.IsVisible)
        {
            EmailBox.Focus();
        }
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
        BackendActions.IsVisible = route == "SignIn" && _operatorClient != null;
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
                await LoadRowsAsync();
            }
        });
        if (AccountFlow.Session is not null)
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

    internal void CancelAccountOperations() => _lifetime.Cancel();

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
        SetForm("SignIn");
        EmailBox.Focus();
    }

    private async Task LoadRowsAsync()
    {
        DirectoryStatus.Text = "Loading instances…";
        Instances.ItemsSource = null;
        var rows = await AccountFlow.Session!.ListRunningInstancesAsync(CancellationToken.None);
        Instances.ItemsSource = rows;
        DirectoryStatus.Text = rows.Count == 0 ? "You have no running instances." : string.Empty;
    }

    private async Task ReturnToSignInAsync()
    {
        AccountFlow.ClearSession();
        Instances.ItemsSource = null;
        DirectoryStatus.Text = string.Empty;
        SetMessage(DirectoryError, null);
        SetForm("SignIn");
        if (Dashboard.IsVisible)
        {
            await _navigation.DispatchAsync("SignedOut");
        }
    }

    private async void SignOutClicked(object? sender, RoutedEventArgs args)
    {
        var session = AccountFlow.Session!;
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

    private async void RefreshClicked(object? sender, RoutedEventArgs args) => await RunAsync(LoadRowsAsync);
    private void CreateInstanceClicked(object? sender, RoutedEventArgs args) => CreateInstanceRequested?.Invoke();
    private void WorldBuilderClicked(object? sender, RoutedEventArgs args) => WorldBuilderRequested?.Invoke();
    private void TileCreatorClicked(object? sender, RoutedEventArgs args) => TileCreatorRequested?.Invoke();
    private void FindLobbyClicked(object? sender, RoutedEventArgs args) => FindLobbyRequested?.Invoke();
}
