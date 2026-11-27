using HawkNet.Core.Server;

namespace HawkNet.CoreUx.Server.Services;

public interface IServerLauncher
{
    /// <summary>Starts the server with the supplied configuration.</summary>
    Task StartAsync(GameHostConfig config, CancellationToken token = default);

    /// <summary>Stops the active server.</summary>
    Task StopAsync(CancellationToken token = default);
}
