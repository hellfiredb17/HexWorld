using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Serialization;
using HawkNet.Backend;
using HawkNet.Core.Server;
using HawkNet.CoreUx.Server.Services;

namespace HawkNet.Desktop.Services;

public sealed class DesktopServerLauncher : IServerLauncher
{
    private readonly string _runtimeConfigPath;
    private readonly JsonSerializerOptions _jsonOptions;
    private readonly Action<IHawkNetServerBuilder>? _configureServer;
    private readonly Func<IOperatorBackend?>? _getDirectoryBackend;
    private readonly SemaphoreSlim _lifecycle = new(1, 1);
    private DesktopInstanceDirectory? _directory;
    private GameHost? _activeHost;

    public GameHost? ActiveHost => _activeHost;

    public string RuntimeConfigPath => _runtimeConfigPath;

    /// <summary>Configures the server launcher with a runtime profile path and an optional host customization.</summary>
    public DesktopServerLauncher(
        string? runtimeConfigPath = null,
        Action<IHawkNetServerBuilder>? configureServer = null,
        Func<IOperatorBackend?>? getDirectoryBackend = null)
    {
        _configureServer = configureServer;
        _getDirectoryBackend = getDirectoryBackend;
        _runtimeConfigPath = runtimeConfigPath ?? Path.Combine(
            AppContext.BaseDirectory,
            "Runtime",
            "game-server.runtime.json");
        _jsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true
        };
        _jsonOptions.Converters.Add(new JsonStringEnumConverter());
    }

    /// <summary>Starts the server with the supplied configuration.</summary>
    public async Task StartAsync(GameHostConfig config, CancellationToken token = default)
    {
        await _lifecycle.WaitAsync(token);
        try
        {
            await StartHostAsync(config, token);
        }
        finally
        {
            _lifecycle.Release();
        }
    }

    /// <summary>Stops the active host and removes its published world from the directory.</summary>
    public async Task StopAsync(CancellationToken token = default)
    {
        await _lifecycle.WaitAsync(token);
        try
        {
            if (_activeHost is not null)
            {
                await _activeHost.StopAsync();
                _activeHost = null;
            }
            if (_directory is not null)
            {
                var result = await _directory.CloseAsync();
                _directory = null;
                if (!result.Success)
                {
                    throw new InvalidOperationException(result.ErrorMessage);
                }
            }
        }
        finally
        {
            _lifecycle.Release();
        }
    }

    private async Task StartHostAsync(GameHostConfig config, CancellationToken token)
    {
        if (_activeHost is not null)
        {
            throw new InvalidOperationException("A HawkNet server is already running.");
        }

        ServerConfiguration.Validate(config).ThrowIfInvalid();
        var backend = _getDirectoryBackend?.Invoke();
        if (_getDirectoryBackend is not null && backend is null)
        {
            throw new InvalidOperationException("Sign in before starting a directory-backed server.");
        }
        EnsurePortIsAvailable(config);

        string? directory = Path.GetDirectoryName(_runtimeConfigPath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        string json = JsonSerializer.Serialize(config, _jsonOptions);
        await File.WriteAllTextAsync(_runtimeConfigPath, json, token);

        GameHost host = HawkNetServer.Create(_runtimeConfigPath, builder => _configureServer?.Invoke(builder));
        try
        {
            await host.BeginAsync();
            if (backend is not null)
            {
                _directory = new DesktopInstanceDirectory(host, backend);
            }
            _activeHost = host;
        }
        catch
        {
            await host.StopAsync();
            throw;
        }
    }

    private static void EnsurePortIsAvailable(GameHostConfig config)
    {
        string host = config.Server.Host;
        int port = config.Server.Port;

        if (!ServerConfiguration.TryResolveBindAddress(host, out IPAddress? address))
        {
            throw new InvalidOperationException(
                $"Server host '{host}' is not a valid IP address. Use an address like 127.0.0.1 or 0.0.0.0.");
        }

        try
        {
            var listener = new TcpListener(address!, port);
            listener.Start();
            listener.Stop();
        }
        catch (SocketException exception)
        {
            throw new InvalidOperationException($"Port {port} on {host} is already in use.", exception);
        }
    }
}
