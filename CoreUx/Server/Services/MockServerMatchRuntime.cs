using HawkNet.Core.Shared;
using HawkNet.CoreUx.Client.World;

namespace HawkNet.CoreUx.Server.Services;

public sealed class MockServerMatchRuntime : IServerMatchRuntime
{
    private ServerMatchSnapshot _snapshot;

    /// <summary>Initializes the simulated runtime with its starting snapshot.</summary>
    public MockServerMatchRuntime()
        : this(new ServerMatchSnapshot
        {
            Payload = new MatchPayload
            {
                VariantId = "base",
                PhaseId = "match",
                PhaseSeconds = 300,
                PhaseStartedAtUtc = DateTime.UtcNow,
                PhaseEndsAtUtc = DateTime.UtcNow.AddMinutes(5),
                Players =
                [
                    new MatchPlayer { PlayerId = 2, DisplayName = "Bravo", IsConnected = true },
                    new MatchPlayer { PlayerId = 1, DisplayName = "Alpha", IsConnected = true }
                ]
            },
            ChatHistory =
            [
                new ChatEntry(1, "Alpha", DateTime.UtcNow, "Match started.")
            ]
        })
    {
    }

    /// <summary>Initializes the simulated runtime with its starting snapshot.</summary>
    public MockServerMatchRuntime(ServerMatchSnapshot snapshot)
    {
        _snapshot = snapshot;
    }

    public event EventHandler<ServerMatchSnapshot>? SnapshotChanged;

    public event EventHandler<MatchPhaseChangeResponse>? PhaseChanged;

    public event EventHandler<ChatEntry>? ChatMessageReceived;

    public event EventHandler<TimeSpan>? GameTimeChanged;

    public event EventHandler<TimeSpan>? PhaseTimeChanged;

    public event EventHandler<WorldSnapshot>? WorldSnapshotChanged;

    public int StopMatchRequestCount { get; private set; }

    public List<string> SentMessages { get; } = new();

    public Func<string, CancellationToken, Task>? SendMessageOverride { get; set; }

    public Func<CancellationToken, Task>? StopMatchOverride { get; set; }

    /// <summary>Returns the current match snapshot for the view.</summary>
    public Task<ServerMatchSnapshot> LoadSnapshotAsync(CancellationToken token = default)
    {
        return Task.FromResult(_snapshot);
    }

    /// <summary>Sends a chat message through the runtime.</summary>
    public async Task SendMessageAsync(string message, CancellationToken token = default)
    {
        SentMessages.Add(message);
        if (SendMessageOverride is not null)
        {
            await SendMessageOverride(message, token);
            return;
        }

        ChatMessageReceived?.Invoke(this, new ChatEntry(0, "Admin", DateTime.UtcNow, message));
    }

    /// <summary>Requests a transition from the match back to the lobby.</summary>
    public async Task StopMatchAsync(CancellationToken token = default)
    {
        StopMatchRequestCount++;
        if (StopMatchOverride is not null)
        {
            await StopMatchOverride(token);
        }
    }

    /// <summary>Replaces the current state with the values from the snapshot.</summary>
    public void ApplySnapshot(ServerMatchSnapshot snapshot)
    {
        _snapshot = snapshot;
        SnapshotChanged?.Invoke(this, snapshot);
        if (snapshot.World is not null)
        {
            WorldSnapshotChanged?.Invoke(this, snapshot.World);
        }
    }

    /// <summary>Publishes the phase change to match listeners.</summary>
    public void ApplyPhaseChange(MatchPhaseChangeResponse phaseChange)
    {
        PhaseChanged?.Invoke(this, phaseChange);
    }

    /// <summary>Publishes the supplied chat entry to listeners.</summary>
    public void AddChatMessage(ChatEntry entry)
    {
        ChatMessageReceived?.Invoke(this, entry);
    }

    /// <summary>Publishes the updated elapsed game time.</summary>
    public void ApplyGameTime(TimeSpan gameTime)
    {
        GameTimeChanged?.Invoke(this, gameTime);
    }

    /// <summary>Publishes the updated elapsed phase time.</summary>
    public void ApplyPhaseTime(TimeSpan phaseTime)
    {
        PhaseTimeChanged?.Invoke(this, phaseTime);
    }

    /// <summary>Completes disposal of the in-memory runtime.</summary>
    public void Dispose()
    {
    }
}
