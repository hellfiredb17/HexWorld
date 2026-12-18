using HawkNet.Backend;
using HawkNet.Core.Server;
using HawkNet.CoreUx.Client.Services;

namespace HawkNet.Desktop.Services;

public sealed partial class DesktopClientServerDiscovery : IClientGameDirectory, IDisposable
{
    private readonly Operator _playerSettings = new();

    public IPlayerSession Player { get; }

    /// <summary>Releases the player session and its dedicated HTTP clients.</summary>
    public void Dispose()
    {
        Player.Dispose();
        _playerSettings.Dispose();
    }

    /// <summary>Looks up games across operators using the desktop backend configuration.</summary>
    public async Task<IReadOnlyList<FoundServer>> FindGamesAsync(CancellationToken token)
    {
        if (Player.Email is not null)
        {
            return await FindGamesAsync(Player, token).ConfigureAwait(false);
        }
        if (_directory is not null)
        {
            return await FindGamesAsync(_directory, token).ConfigureAwait(false);
        }

        using var settings = new Operator();
        var backend = await LoadBackendAsync(settings, token).ConfigureAwait(false);
        if (backend is not IJoinableGameDirectory directory)
        {
            throw new InvalidOperationException("Configure a backend with game discovery in Desktop.");
        }

        return await FindGamesAsync(directory, token).ConfigureAwait(false);
    }

    private async Task<IOperatorSession> AuthenticatePlayerAsync(string email, string password, CancellationToken token)
    {
        var backend = _directory as IOperatorBackend ?? await LoadBackendAsync(_playerSettings, token).ConfigureAwait(false);
        return await backend.SignInAsync(email, password, token).ConfigureAwait(false);
    }

    private static async Task<IOperatorBackend> LoadBackendAsync(Operator settings, CancellationToken token)
    {
        string configPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "HawkNet", "Config", "operator.json");
        var status = await settings.ConfigureFromFileAsync(configPath, token).ConfigureAwait(false);
        if (!status.Success)
        {
            throw new InvalidDataException(status.ErrorMessage);
        }
        if (!settings.IsReady)
        {
            throw new InvalidOperationException("Configure a backend with game discovery in Desktop.");
        }

        return settings.CreateBackend();
    }

    private static async Task<IReadOnlyList<FoundServer>> FindGamesAsync(IJoinableGameDirectory directory, CancellationToken token)
    {
        var games = await directory.ListJoinableGamesAsync(token).ConfigureAwait(false);
        return games.Select(game => new FoundServer
        {
            InstanceId = game.Id,
            Host = game.Host,
            Port = game.Port,
            Name = game.ServerName,
            Protocol = game.Transport switch
            {
                "udp" => TransportProtocol.Udp,
                "tcp" => TransportProtocol.Tcp,
                _ => throw new InvalidDataException($"Unsupported game transport '{game.Transport}'.")
            }
        }).ToArray();
    }
}
