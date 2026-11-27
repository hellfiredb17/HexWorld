using HawkNet.Core.Client;

namespace HawkNet.CoreUx.Client.Services;

public interface IClientLauncher
{
    /// <summary>Connects the client to the configured server.</summary>
    Task ConnectAsync(GameClientConfig config, CancellationToken token = default);

    /// <summary>Closes the current connection.</summary>
    Task DisconnectAsync(CancellationToken token = default);
}
