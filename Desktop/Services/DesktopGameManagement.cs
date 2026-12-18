using ClanIronSim.HawkNet.Hosting;
using HawkNet.Backend;

namespace HawkNet.Desktop.Services;

public sealed class DesktopGameManagement : GameManagement
{
    /// <summary>Uses the desktop profile and the local user's storage unless overridden.</summary>
    public DesktopGameManagement(Func<IOperatorSession?> getSession, string? serverConfigPath = null, string? runtimeDirectory = null)
        : base(getSession,
            serverConfigPath ?? Path.Combine(AppContext.BaseDirectory, "Config", "game-server.json"),
            runtimeDirectory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HawkNet", "Games"))
    {
    }
}
