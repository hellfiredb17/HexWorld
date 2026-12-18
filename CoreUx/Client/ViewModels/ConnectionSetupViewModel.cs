using System.Collections.ObjectModel;
using System.Windows.Input;
using HawkNet.Core.Client;
using HawkNet.Core.Server;
using HawkNet.Core.Shared;
using HawkNet.CoreUx.Client.Services;
using HawkNet.CoreUx.Common.Infrastructure;
using HawkNet.CoreUx.Common.Services;

namespace HawkNet.CoreUx.Client.ViewModels;

public sealed class ConnectionSetupViewModel : ObservableObject
{
    private readonly IClientLauncher _clientLauncher;
    private readonly IClientServerDiscovery _serverDiscovery;
    private readonly GameClientConfig _sourceConfig;
    private string _statusMessage = "Ready to connect.";
    private bool _isConnecting;
    private bool _isSearching;
    private CancellationTokenSource? _searchCancellation;
    private FoundServerViewModel? _selectedServer;
    private string _playerEmail = string.Empty;
    private string _playerPassword = string.Empty;
    private bool _signingOut;
    private int _scanPort = 7777;
    private string _host = "127.0.0.1";
    private int _port = 7777;
    private int _heartbeatIntervalSeconds = 15;
    private bool _reconnectEnabled = true;
    private int _receiveBufferSize = 8192;
    private int _sendBufferSize = 8192;
    private bool _noDelay = true;
	private TransportProtocol _protocol = TransportProtocol.Tcp;
    private int _udpMaxDatagramBytes = 1200;
    private int _udpReliableWindowSize = 32;
    private int _udpReorderCapacity = 32;
    private int _udpInitialRetransmitMilliseconds = 250;
    private int _udpMinimumRetransmitMilliseconds = 100;
    private int _udpMaximumRetransmitMilliseconds = 2000;
    private int _udpMaximumRetries = 6;
    private int _udpAcknowledgementDelayMilliseconds = 20;

    /// <summary>Initializes the connection form and its launch and discovery commands.</summary>
    public ConnectionSetupViewModel()
        : this(new GameClientConfig(), new MockClientLauncher(), new MockClientServerDiscovery())
    {
    }

    /// <summary>Initializes the connection form and its launch and discovery commands.</summary>
    public ConnectionSetupViewModel(
        GameClientConfig config,
        IClientLauncher clientLauncher,
        IClientServerDiscovery? serverDiscovery = null)
    {
        _sourceConfig = config;
        _clientLauncher = clientLauncher;
        _serverDiscovery = serverDiscovery ?? new MockClientServerDiscovery();
        HostOptions = ["127.0.0.1", "localhost", "::1"];
		ProtocolOptions = [TransportProtocol.Tcp, TransportProtocol.Udp];
        ConnectCommand = new AsyncRelayCommand(ConnectAsync, () => !IsConnecting);
        SearchCommand = new RelayCommand(() => StartOrStopSearch(false));
        FindGamesCommand = new RelayCommand(() => StartOrStopSearch(true));
        FindPlayerGamesCommand = new RelayCommand(() => StartOrStopSearch(true, true));
        SignOutPlayerCommand = new AsyncRelayCommand(SignOutPlayerAsync);
        LoadFromConfig(config);
    }

    public string[] HostOptions { get; }

	public TransportProtocol[] ProtocolOptions { get; }

    public ICommand ConnectCommand { get; }

    public ICommand FindGamesCommand { get; }
    public ICommand FindPlayerGamesCommand { get; }
    public ICommand SignOutPlayerCommand { get; }
    public bool IsPlayerSignedIn => _serverDiscovery is IClientGameDirectory { Player.Email: not null };
    public string? SignedInEmail => (_serverDiscovery as IClientGameDirectory)?.Player.Email;
    public string JoinCaption => IsPlayerSignedIn ? "Join" : "Sign in and join";

    public bool SupportsGameDirectory => _serverDiscovery is IClientGameDirectory;

    public ICommand SearchCommand { get; }

    public ObservableCollection<FoundServerViewModel> FoundServers { get; } = new();

    public string SearchButtonText => IsSearching ? "Stop" : "Search";

    public event EventHandler<GameClientConfig>? ConnectRequested;

    public event EventHandler<GameClientConfig>? Connected;

    public event EventHandler<string>? ConnectFailed;

    public event EventHandler<LoadingTransitionRequest>? LoadingTransitionRequested;

    public string StatusMessage
    {
        get => _statusMessage;
        set => SetProperty(ref _statusMessage, value);
    }

    public bool IsConnecting
    {
        get => _isConnecting;
        private set
        {
            if (SetProperty(ref _isConnecting, value) && ConnectCommand is AsyncRelayCommand command)
            {
                command.RaiseCanExecuteChanged();
            }
        }
    }

    public bool IsSearching
    {
        get => _isSearching;
        private set
        {
            if (SetProperty(ref _isSearching, value))
            {
                OnPropertyChanged(nameof(SearchButtonText));
            }
        }
    }

    public bool RequiresPlayerSignIn => SelectedServer?.InstanceId is not null;

    public string PlayerEmail
    {
        get => _playerEmail;
        set => SetProperty(ref _playerEmail, value);
    }

    public string PlayerPassword
    {
        get => _playerPassword;
        set => SetProperty(ref _playerPassword, value);
    }

    public FoundServerViewModel? SelectedServer
    {
        get => _selectedServer;
        set
        {
            if (!SetProperty(ref _selectedServer, value))
            {
                return;
            }
            PlayerPassword = string.Empty;
            OnPropertyChanged(nameof(RequiresPlayerSignIn));
            if (value is null)
            {
                return;
            }

            Host = value.Host;
            Port = value.Port;
            Protocol = value.Protocol ?? Protocol;
            StatusMessage = RequiresPlayerSignIn
                ? (IsPlayerSignedIn ? $"Ready to join {value.Name}." : $"Sign in to join {value.Name}.")
                : $"Selected {value.EndpointText}.";
        }
    }

    public int ScanPort
    {
        get => _scanPort;
        set => SetProperty(ref _scanPort, value);
    }

    public string Host
    {
        get => _host;
        set => SetProperty(ref _host, value);
    }

    public int Port
    {
        get => _port;
        set => SetProperty(ref _port, value);
    }

    public int HeartbeatIntervalSeconds
    {
        get => _heartbeatIntervalSeconds;
        set => SetProperty(ref _heartbeatIntervalSeconds, value);
    }

    public bool ReconnectEnabled
    {
        get => _reconnectEnabled;
        set => SetProperty(ref _reconnectEnabled, value);
    }

    public int ReceiveBufferSize
    {
        get => _receiveBufferSize;
        set => SetProperty(ref _receiveBufferSize, value);
    }

    public int SendBufferSize
    {
        get => _sendBufferSize;
        set => SetProperty(ref _sendBufferSize, value);
    }

    public bool NoDelay
    {
        get => _noDelay;
        set => SetProperty(ref _noDelay, value);
    }

	public TransportProtocol Protocol
	{
		get => _protocol;
		set
        {
            if (SetProperty(ref _protocol, value))
			{
				OnPropertyChanged(nameof(IsUdpSelected));
			}
		}
	}

    public bool IsUdpSelected => Protocol == TransportProtocol.Udp;
    public int UdpMaxDatagramBytes { get => _udpMaxDatagramBytes; set => SetProperty(ref _udpMaxDatagramBytes, value); }
    public int UdpReliableWindowSize { get => _udpReliableWindowSize; set => SetProperty(ref _udpReliableWindowSize, value); }
    public int UdpReorderCapacity { get => _udpReorderCapacity; set => SetProperty(ref _udpReorderCapacity, value); }
    public int UdpInitialRetransmitMilliseconds { get => _udpInitialRetransmitMilliseconds; set => SetProperty(ref _udpInitialRetransmitMilliseconds, value); }
    public int UdpMinimumRetransmitMilliseconds { get => _udpMinimumRetransmitMilliseconds; set => SetProperty(ref _udpMinimumRetransmitMilliseconds, value); }
    public int UdpMaximumRetransmitMilliseconds { get => _udpMaximumRetransmitMilliseconds; set => SetProperty(ref _udpMaximumRetransmitMilliseconds, value); }
    public int UdpMaximumRetries { get => _udpMaximumRetries; set => SetProperty(ref _udpMaximumRetries, value); }
    public int UdpAcknowledgementDelayMilliseconds { get => _udpAcknowledgementDelayMilliseconds; set => SetProperty(ref _udpAcknowledgementDelayMilliseconds, value); }

    /// <summary>Builds a configuration using the values entered in the settings form.</summary>
    public GameClientConfig ToConfig()
    {
        return _sourceConfig with
        {
            JoinTicket = null,
            Server = _sourceConfig.Server with
            {
                Host = Host,
                Port = Port
            },
            Networking = _sourceConfig.Networking with
            {
				Protocol = Protocol,
                HeartbeatIntervalSeconds = HeartbeatIntervalSeconds,
                ReconnectEnabled = ReconnectEnabled,
                ReceiveBufferSize = ReceiveBufferSize,
                SendBufferSize = SendBufferSize,
                UdpDelivery = _sourceConfig.Networking.UdpDelivery with
                {
                    MaxDatagramBytes = UdpMaxDatagramBytes,
                    ReliableWindowSize = UdpReliableWindowSize,
                    ReorderCapacity = UdpReorderCapacity,
                    InitialRetransmitMilliseconds = UdpInitialRetransmitMilliseconds,
                    MinimumRetransmitMilliseconds = UdpMinimumRetransmitMilliseconds,
                    MaximumRetransmitMilliseconds = UdpMaximumRetransmitMilliseconds,
                    MaximumRetries = UdpMaximumRetries,
                    AcknowledgementDelayMilliseconds = UdpAcknowledgementDelayMilliseconds
                },
                NoDelay = NoDelay
            }
        };
    }

    private void LoadFromConfig(GameClientConfig config)
    {
        Host = config.Server.Host;
        Port = config.Server.Port;
        HeartbeatIntervalSeconds = config.Networking.HeartbeatIntervalSeconds;
		Protocol = config.Networking.Protocol;
        ReconnectEnabled = config.Networking.ReconnectEnabled;
        ReceiveBufferSize = config.Networking.ReceiveBufferSize;
        SendBufferSize = config.Networking.SendBufferSize;
        UdpMaxDatagramBytes = config.Networking.UdpDelivery.MaxDatagramBytes;
        UdpReliableWindowSize = config.Networking.UdpDelivery.ReliableWindowSize;
        UdpReorderCapacity = config.Networking.UdpDelivery.ReorderCapacity;
        UdpInitialRetransmitMilliseconds = config.Networking.UdpDelivery.InitialRetransmitMilliseconds;
        UdpMinimumRetransmitMilliseconds = config.Networking.UdpDelivery.MinimumRetransmitMilliseconds;
        UdpMaximumRetransmitMilliseconds = config.Networking.UdpDelivery.MaximumRetransmitMilliseconds;
        UdpMaximumRetries = config.Networking.UdpDelivery.MaximumRetries;
        UdpAcknowledgementDelayMilliseconds = config.Networking.UdpDelivery.AcknowledgementDelayMilliseconds;
        NoDelay = config.Networking.NoDelay;
    }

    private async Task EnsurePlayerAsync(IClientGameDirectory directory, string password, CancellationToken token)
    {
        if (!IsPlayerSignedIn)
        {
            if (string.IsNullOrWhiteSpace(PlayerEmail) || password.Length == 0)
            {
                throw new InvalidOperationException("Enter your player email and password to join.");
            }
            StatusMessage = "Signing in…";
            await directory.Player.SignInAsync(PlayerEmail.Trim(), password, token);
            NotifySession();
        }
    }

    private void NotifySession()
    {
        OnPropertyChanged(nameof(IsPlayerSignedIn));
        OnPropertyChanged(nameof(SignedInEmail));
        OnPropertyChanged(nameof(JoinCaption));
    }

    private void ClearPlayerSelection()
    {
        SelectedServer = null;
        FoundServers.Clear();
        PlayerPassword = string.Empty;
        Host = _sourceConfig.Server.Host;
        Port = _sourceConfig.Server.Port;
        Protocol = _sourceConfig.Networking.Protocol;
    }

    private async Task SignOutPlayerAsync(CancellationToken token)
    {
        if (IsConnecting || IsSearching || _serverDiscovery is not IClientGameDirectory directory)
        {
            return;
        }
        _signingOut = true;
        PlayerEmail = string.Empty;
        ClearPlayerSelection();
        try
        {
            await directory.Player.SignOutAsync(token);
            StatusMessage = "Signed out.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Sign-out failed: {ex.Message}";
        }
        finally
        {
            _signingOut = false;
            NotifySession();
        }
    }

    private async Task ConnectAsync(CancellationToken token)
    {
        if (_signingOut || IsSearching)
        {
            return;
        }
        IsConnecting = true;
        GameClientConfig config = ToConfig();
        if (SelectedServer is { InstanceId: Guid instanceId } server)
        {
            string password = PlayerPassword;
            PlayerPassword = string.Empty;
            try
            {
                if (server.Host != Host || server.Port != Port || server.Protocol != Protocol)
                {
                    throw new InvalidOperationException("Select the game again to use its advertised connection settings.");
                }
                var directory = (IClientGameDirectory)_serverDiscovery;
                await EnsurePlayerAsync(directory, password, token);
                var ticket = await directory.Player.IssueGameTicketAsync(instanceId, token);
                if (ticket == Guid.Empty || !ReferenceEquals(server, SelectedServer))
                {
                    throw new InvalidOperationException("Select the game again and retry.");
                }
                config = config with { JoinTicket = ticket };
            }
            catch (Exception ex)
            {
                if (ex is HawkNet.Backend.OperatorSignInRequiredException)
                {
                    ClearPlayerSelection();
                }
                IsConnecting = false;
                StatusMessage = ex.Message;
                NotifySession();
                ConnectFailed?.Invoke(this, StatusMessage);
                return;
            }
        }
        StatusMessage = $"Connecting to {Host}:{Port}...";
        ConnectRequested?.Invoke(this, config);

        if (LoadingTransitionRequested is not null)
        {
            LoadingTransitionRequested.Invoke(
                this,
                new LoadingTransitionRequest(
                    TransitionKeys.ClientConnected,
                    transitionToken => RunConnectAsync(config, transitionToken)));
            return;
        }

        await RunConnectAsync(config, token);
    }

    private void StartOrStopSearch(bool useDirectory, bool signedIn = false)
    {
        if (_signingOut || IsConnecting)
        {
            return;
        }
        if (IsSearching)
        {
            _searchCancellation?.Cancel();
            StatusMessage = "Stopping search...";
            return;
        }

        _ = RunSearchAsync(useDirectory, signedIn);
    }

    private async Task RunSearchAsync(bool useDirectory, bool signedIn)
    {
        string password = PlayerPassword;
        PlayerPassword = string.Empty;
        if (signedIn && !IsPlayerSignedIn && (string.IsNullOrWhiteSpace(PlayerEmail) || password.Length == 0))
        {
            StatusMessage = "Enter your email and password to include reserved games.";
            return;
        }
        using var searchCancellation = new CancellationTokenSource();
        _searchCancellation = searchCancellation;
        int scanPort = ScanPort;
		TransportProtocol scanProtocol = Protocol;
        IsSearching = true;

        SelectedServer = null;
        FoundServers.Clear();
        StatusMessage = useDirectory ? "Finding joinable games..." : $"Searching current network for {scanProtocol} servers on port {scanPort}...";
        try
        {
            if (signedIn && _serverDiscovery is IClientGameDirectory authenticated)
            {
                await EnsurePlayerAsync(authenticated, password, searchCancellation.Token);
            }
            IReadOnlyList<FoundServer> results = useDirectory && _serverDiscovery is IClientGameDirectory directory
                ? await directory.FindGamesAsync(searchCancellation.Token)
                : await Task.Run(
				() => _serverDiscovery.SearchAsync(scanPort, scanProtocol, searchCancellation.Token),
                searchCancellation.Token);
            foreach (FoundServer server in results)
            {
                AddOrUpdateFoundServer(server);
            }

            StatusMessage = results.Count == 0
                ? "No servers found."
                : $"Found {results.Count} server(s).";
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Search stopped.";
        }
        catch (Exception exception)
        {
            if (exception is HawkNet.Backend.OperatorSignInRequiredException)
            {
                ClearPlayerSelection();
            }
            StatusMessage = $"Search failed: {exception.Message}";
        }
        finally
        {
            if (ReferenceEquals(_searchCancellation, searchCancellation))
            {
                _searchCancellation = null;
            }

            NotifySession();
            IsSearching = false;
        }
    }

    private void AddOrUpdateFoundServer(FoundServer server)
    {
        FoundServerViewModel? existing = FoundServers.FirstOrDefault(found =>
            found.InstanceId == server.InstanceId && string.Equals(found.Host, server.Host, StringComparison.OrdinalIgnoreCase)
            && found.Port == server.Port && found.Protocol == server.Protocol);
        if (existing is not null)
        {
            return;
        }

        var viewModel = new FoundServerViewModel(server);
        FoundServers.Add(viewModel);
    }

    private async Task RunConnectAsync(GameClientConfig config, CancellationToken token)
    {
        try
        {
            ValidateConfig(config);
            await _clientLauncher.ConnectAsync(config, token);
            StatusMessage = $"Connected to {Host}:{Port}.";
            Connected?.Invoke(this, config);
        }
        catch (Exception exception)
        {
            StatusMessage = $"Connect failed: {exception.Message}";
            ConnectFailed?.Invoke(this, exception.Message);
            throw;
        }
        finally
        {
            IsConnecting = false;
        }
    }

    private static void ValidateConfig(GameClientConfig config)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(config.Server.Host))
		{
			errors.Add("Server host cannot be empty.");
		}

		if (config.Server.Port is < 1 or > 65535)
		{
			errors.Add("Server port must be between 1 and 65535.");
		}

		if (config.Networking.ReceiveBufferSize <= 0)
		{
			errors.Add("Receive buffer size must be greater than zero.");
		}

		if (config.Networking.SendBufferSize <= 0)
		{
			errors.Add("Send buffer size must be greater than zero.");
		}

		if (config.Networking.HeartbeatIntervalSeconds <= 0)
		{
			errors.Add("Heartbeat interval must be greater than zero.");
		}

		errors.AddRange(UdpDeliveryConfiguration.Validate(config.Networking.UdpDelivery));
        if (errors.Count > 0)
		{
			throw new InvalidOperationException(string.Join(" ", errors));
		}
	}
}
