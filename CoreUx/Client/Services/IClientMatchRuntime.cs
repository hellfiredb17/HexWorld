using HawkNet.Core.Shared;
using HawkNet.CoreUx.Client.World;

namespace HawkNet.CoreUx.Client.Services;

public interface IClientMatchRuntime : IDisposable
{
    event EventHandler<ClientMatchSnapshot>? SnapshotChanged;

    event EventHandler<MatchPhaseChangeResponse>? PhaseChanged;

    event EventHandler<ChatEntry>? ChatMessageReceived;

    event EventHandler<WorldSnapshot>? WorldSnapshotChanged;

    event EventHandler<WorldEntitySnapshot>? WorldEntityChanged;

    /// <summary>Returns the current match snapshot for the view.</summary>
    Task<ClientMatchSnapshot> LoadSnapshotAsync(CancellationToken token = default);

    /// <summary>Requests the current world state for the specified region.</summary>
    Task RequestWorldStateAsync(string regionId, CancellationToken token = default);

    /// <summary>Requests movement to the destination in world coordinates.</summary>
    Task SendMoveCommandAsync(WorldPoint destination, CancellationToken token = default);

    /// <summary>Sends a chat message through the runtime.</summary>
    Task SendMessageAsync(string message, CancellationToken token = default);

    /// <summary>Sends a game command with its identifier and payload.</summary>
    Task SendCommandAsync(string commandId, string payloadText, CancellationToken token = default);
}
