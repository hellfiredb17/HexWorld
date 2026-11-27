using HawkNet.Core.Shared;

namespace HawkNet.CoreUx.Server.Services;

public sealed class MockChatLobbyRuntime : IChatLobbyRuntime
{
    private ChatLobbySnapshot _snapshot;

    /// <summary>Initializes the simulated runtime with its starting snapshot.</summary>
    public MockChatLobbyRuntime()
        : this(new ChatLobbySnapshot
        {
            Players =
            [
                new ChatLobbyPlayer { PlayerId = 2, DisplayName = "Bravo", IsReady = false },
                new ChatLobbyPlayer { PlayerId = 1, DisplayName = "Alpha", IsReady = true }
            ],
            ChatHistory =
            [
                new ChatEntry(1, "Alpha", DateTime.UtcNow, "Server lobby is ready.")
            ],
            ReadyState = new ChatLobbyReadyStateResponse
            {
                Players =
                [
                    new ChatLobbyReadyPlayer { PlayerId = 1, DisplayName = "Alpha", IsReady = true },
                    new ChatLobbyReadyPlayer { PlayerId = 2, DisplayName = "Bravo", IsReady = false }
                ],
                ReadyPlayerCount = 1,
                RequiredReadyPlayerCount = 2,
                ReadyPercentage = 50f
            }
        })
    {
    }

    /// <summary>Initializes the simulated runtime with its starting snapshot.</summary>
    public MockChatLobbyRuntime(ChatLobbySnapshot snapshot)
    {
        _snapshot = snapshot;
    }

    public event EventHandler<ChatLobbySnapshot>? SnapshotChanged;

    public event EventHandler<ChatEntry>? ChatMessageReceived;

    public event EventHandler<ChatLobbyReadyStateResponse>? ReadyStateChanged;

    public event EventHandler<ChatLobbyCountdownResponse?>? CountdownChanged;

    public event EventHandler? MatchStarted;

    public List<string> SentMessages { get; } = new();

    public int StartMatchRequestCount { get; private set; }

    public Func<string, CancellationToken, Task>? SendMessageOverride { get; set; }

    public Func<CancellationToken, Task>? StartMatchOverride { get; set; }

    /// <summary>Returns the current lobby roster, chat history, and readiness snapshot.</summary>
    public Task<ChatLobbySnapshot> LoadSnapshotAsync(CancellationToken token = default)
    {
        return Task.FromResult(_snapshot);
    }

    /// <summary>Sends a chat message through the runtime.</summary>
    public async Task SendMessageAsync(string message, CancellationToken token = default)
    {
        if (SendMessageOverride is not null)
        {
            await SendMessageOverride(message, token);
            return;
        }

        SentMessages.Add(message);
        var entry = new ChatEntry(0, "Server", DateTime.UtcNow, message);
        ChatMessageReceived?.Invoke(this, entry);
    }

    /// <summary>Requests a transition from the lobby to the match.</summary>
    public async Task StartMatchAsync(CancellationToken token = default)
    {
        StartMatchRequestCount++;
        if (StartMatchOverride is not null)
        {
            await StartMatchOverride(token);
        }
    }

    /// <summary>Replaces the current state with the values from the snapshot.</summary>
    public void ApplySnapshot(ChatLobbySnapshot snapshot)
    {
        _snapshot = snapshot;
        SnapshotChanged?.Invoke(this, snapshot);
    }

    /// <summary>Stores the new readiness snapshot and notifies listeners.</summary>
    public void ApplyReadyState(ChatLobbyReadyStateResponse readyState)
    {
        _snapshot = _snapshot with { ReadyState = readyState };
        ReadyStateChanged?.Invoke(this, readyState);
    }

    /// <summary>Updates the lobby countdown from the supplied status.</summary>
    public void ApplyCountdown(ChatLobbyCountdownResponse? countdown)
    {
        _snapshot = _snapshot with { Countdown = countdown };
        CountdownChanged?.Invoke(this, countdown);
    }

    /// <summary>Publishes the supplied chat entry to listeners.</summary>
    public void AddChatMessage(ChatEntry entry)
    {
        ChatMessageReceived?.Invoke(this, entry);
    }

    /// <summary>Raises the match-started event.</summary>
    public void CompleteMatchStart()
    {
        MatchStarted?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Completes disposal of the in-memory runtime.</summary>
    public void Dispose()
    {
    }
}
