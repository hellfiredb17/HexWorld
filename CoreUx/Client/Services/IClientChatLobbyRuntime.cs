using HawkNet.Core.Shared;

namespace HawkNet.CoreUx.Client.Services;

public interface IClientChatLobbyRuntime : IDisposable
{
    event EventHandler<ClientChatLobbySnapshot>? SnapshotChanged;

    event EventHandler<ChatEntry>? ChatMessageReceived;

    event EventHandler<ChatLobbyReadyStateResponse>? ReadyStateChanged;

    event EventHandler<ChatLobbyCountdownResponse>? CountdownChanged;

    /// <summary>Returns the current lobby roster, chat history, and readiness snapshot.</summary>
    Task<ClientChatLobbySnapshot> LoadSnapshotAsync(CancellationToken token = default);

    /// <summary>Sends a chat message through the runtime.</summary>
    Task SendMessageAsync(string message, CancellationToken token = default);

    /// <summary>Requests a new display name for the local player.</summary>
    Task ChangeDisplayNameAsync(string displayName, CancellationToken token = default);

    /// <summary>Sends the local player's ready status to the lobby.</summary>
    Task SetReadyAsync(bool isReady, CancellationToken token = default);
}
