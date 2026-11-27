using HawkNet.Core.Client;

namespace HawkNet.CoreUx.Client.Services;

public sealed class MockClientLauncher : IClientLauncher
{
    public int ConnectRequestCount { get; private set; }

    public int DisconnectRequestCount { get; private set; }

    public GameClientConfig? LastConfig { get; private set; }

    public Func<GameClientConfig, CancellationToken, Task>? ConnectOverride { get; set; }

    public Func<CancellationToken, Task>? DisconnectOverride { get; set; }

    /// <summary>Records the connection settings and runs the configured test callback.</summary>
    public async Task ConnectAsync(GameClientConfig config, CancellationToken token = default)
    {
        ConnectRequestCount++;
        LastConfig = config;
        if (ConnectOverride is not null)
        {
            await ConnectOverride(config, token);
        }
    }

    /// <summary>Records the disconnect request and runs the configured test callback.</summary>
    public async Task DisconnectAsync(CancellationToken token = default)
    {
        DisconnectRequestCount++;
        if (DisconnectOverride is not null)
        {
            await DisconnectOverride(token);
        }
    }
}
