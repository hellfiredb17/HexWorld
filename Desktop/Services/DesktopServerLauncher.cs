using ClanIronSim.HawkNet.Hosting;
using HawkNet.Backend;
using HawkNet.Core.Server;
using HawkNet.CoreUx.Server.Services;

namespace HawkNet.Desktop.Services;

public sealed class DesktopServerLauncher : ServerLauncher, IServerLauncher
{
    /// <summary>Adapts a shared game launcher to the desktop server controls.</summary>
    public DesktopServerLauncher(string? runtimeConfigPath = null,
        Action<IHawkNetServerBuilder>? configureServer = null, Func<IOperatorBackend?>? getDirectoryBackend = null)
        : base(runtimeConfigPath ?? Path.Combine(AppContext.BaseDirectory, "Runtime", "game-server.runtime.json"),
            configureServer, getDirectoryBackend)
    {
    }
}
