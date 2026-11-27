using HawkNet.Core.Shared;

namespace HawkNet.CoreUx.Server.Services;

public interface IChatLobbyRuntime : IDisposable
{
    event EventHandler<ChatLobbySnapshot>? SnapshotChanged;

    event EventHandler<ChatEntry>? ChatMessageReceived;

    event EventHandler<ChatLobbyReadyStateResponse>? ReadyStateChanged;

    event EventHandler<ChatLobbyCountdownResponse?>? CountdownChanged;

    event EventHandler? MatchStarted;

    /// <summary>Returns the current lobby roster, chat history, and readiness snapshot.</summary>
    Task<ChatLobbySnapshot> LoadSnapshotAsync(CancellationToken token = default);

    /// <summary>Sends a chat message through the runtime.</summary>
    Task SendMessageAsync(string message, CancellationToken token = default);

    /// <summary>Requests a transition from the lobby to the match.</summary>
    Task StartMatchAsync(CancellationToken token = default);
}
