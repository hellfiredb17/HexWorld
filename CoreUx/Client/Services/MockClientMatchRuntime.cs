using HawkNet.Core.Shared;
using HawkNet.CoreUx.Client.World;

namespace HawkNet.CoreUx.Client.Services;

public sealed class MockClientMatchRuntime : IClientMatchRuntime
{
    private ClientMatchSnapshot _snapshot = new()
    {
        Payload = new MatchPayload
        {
            VariantId = "base",
            PhaseId = "pre_match",
            PhaseStartedAtUtc = DateTime.UtcNow,
            PhaseEndsAtUtc = DateTime.UtcNow.AddSeconds(30)
        }
    };

    public event EventHandler<ClientMatchSnapshot>? SnapshotChanged;

    public event EventHandler<MatchPhaseChangeResponse>? PhaseChanged;

    public event EventHandler<ChatEntry>? ChatMessageReceived;

    public event EventHandler<WorldSnapshot>? WorldSnapshotChanged;

    public event EventHandler<WorldEntitySnapshot>? WorldEntityChanged;

    public List<string> SentMessages { get; } = new();

    public List<(string CommandId, string PayloadText)> SentCommands { get; } = new();

    public List<string> RequestedRegions { get; } = new();

    public List<WorldPoint> MoveRequests { get; } = new();

    /// <summary>Returns the current match snapshot for the view.</summary>
    public Task<ClientMatchSnapshot> LoadSnapshotAsync(CancellationToken token = default)
    {
        return Task.FromResult(_snapshot);
    }

    /// <summary>Records the requested region and publishes the available world snapshot.</summary>
    public Task RequestWorldStateAsync(string regionId, CancellationToken token = default)
    {
        RequestedRegions.Add(regionId);
        if (_snapshot.World is not null)
        {
            WorldSnapshotChanged?.Invoke(this, _snapshot.World);
        }

        return Task.CompletedTask;
    }

    /// <summary>Records the requested move destination.</summary>
    public Task SendMoveCommandAsync(WorldPoint destination, CancellationToken token = default)
    {
        MoveRequests.Add(destination);
        return Task.CompletedTask;
    }

    /// <summary>Sends a chat message through the runtime.</summary>
    public Task SendMessageAsync(string message, CancellationToken token = default)
    {
        SentMessages.Add(message);
        ChatMessageReceived?.Invoke(this, new ChatEntry(1, "Player 1", DateTime.UtcNow, message));
        return Task.CompletedTask;
    }

    /// <summary>Records the submitted command ID and text payload.</summary>
    public Task SendCommandAsync(string commandId, string payloadText, CancellationToken token = default)
    {
        SentCommands.Add((commandId, payloadText));
        return Task.CompletedTask;
    }

    /// <summary>Replaces the current state with the values from the snapshot.</summary>
    public void ApplySnapshot(ClientMatchSnapshot snapshot)
    {
        _snapshot = snapshot;
        SnapshotChanged?.Invoke(this, snapshot);
        if (snapshot.World is not null)
        {
            WorldSnapshotChanged?.Invoke(this, snapshot.World);
        }
    }

    /// <summary>Announces the supplied match phase to listeners.</summary>
    public void ApplyPhase(MatchPhaseChangeResponse phase)
    {
        PhaseChanged?.Invoke(this, phase);
    }

    /// <summary>Replaces the world snapshot and notifies listeners.</summary>
    public void ApplyWorld(WorldSnapshot snapshot)
    {
        _snapshot = _snapshot with { World = snapshot };
        WorldSnapshotChanged?.Invoke(this, snapshot);
    }

    /// <summary>Publishes the entity update to world listeners.</summary>
    public void ApplyEntity(WorldEntitySnapshot snapshot)
    {
        WorldEntityChanged?.Invoke(this, snapshot);
    }

    /// <summary>Completes disposal of the in-memory runtime.</summary>
    public void Dispose()
    {
    }
}
