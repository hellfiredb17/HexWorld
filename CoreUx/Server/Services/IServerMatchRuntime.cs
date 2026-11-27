using HawkNet.Core.Shared;
using HawkNet.CoreUx.Client.World;

namespace HawkNet.CoreUx.Server.Services;

public interface IServerMatchRuntime : IDisposable
{
    event EventHandler<ServerMatchSnapshot>? SnapshotChanged;

    event EventHandler<MatchPhaseChangeResponse>? PhaseChanged;

    event EventHandler<ChatEntry>? ChatMessageReceived;

    event EventHandler<TimeSpan>? GameTimeChanged;

    event EventHandler<TimeSpan>? PhaseTimeChanged;

    event EventHandler<WorldSnapshot>? WorldSnapshotChanged;

    /// <summary>Returns the current match snapshot for the view.</summary>
    Task<ServerMatchSnapshot> LoadSnapshotAsync(CancellationToken token = default);

    /// <summary>Sends a chat message through the runtime.</summary>
    Task SendMessageAsync(string message, CancellationToken token = default);

    /// <summary>Requests a transition from the match back to the lobby.</summary>
    Task StopMatchAsync(CancellationToken token = default);

	/// <summary>Selects the region used for subsequent world monitoring updates.</summary>
	Task SelectRegionAsync(string regionId, CancellationToken token = default) => Task.CompletedTask;
}
