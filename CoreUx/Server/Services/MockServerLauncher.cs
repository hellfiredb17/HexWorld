using HawkNet.Core.Server;

namespace HawkNet.CoreUx.Server.Services;

public sealed class MockServerLauncher : IServerLauncher
{
    public GameHostConfig? LastStartedConfig { get; private set; }

    public int StopRequestCount { get; private set; }

    /// <summary>Records the supplied configuration as the active mock server.</summary>
    public Task StartAsync(GameHostConfig config, CancellationToken token = default)
    {
        LastStartedConfig = config;
        return Task.CompletedTask;
    }

    /// <summary>Records a stop request and clears the active mock configuration.</summary>
    public Task StopAsync(CancellationToken token = default)
    {
        StopRequestCount++;
        LastStartedConfig = null;
        return Task.CompletedTask;
    }
}
