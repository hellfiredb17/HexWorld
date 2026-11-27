namespace HawkNet.CoreUx.Client.Services;

public sealed class MockClientStateManager : IClientStateManager
{
    public event EventHandler<ClientStateChangedEventArgs>? StateChanged;

    public event EventHandler<ClientStateEntryFailedEventArgs>? StateEntryFailed;

    public event EventHandler<ClientDisconnectedEventArgs>? Disconnected;

    public string? CurrentStateId { get; private set; }

    /// <summary>Sets the current state ID and raises the state change event.</summary>
    public void ChangeState(string stateId)
    {
        CurrentStateId = stateId;
        StateChanged?.Invoke(this, new ClientStateChangedEventArgs(stateId));
    }

    /// <summary>Raises the disconnection event with its reason.</summary>
    public void Disconnect(string message = "Disconnected.", bool isExpected = false)
    {
        Disconnected?.Invoke(this, new ClientDisconnectedEventArgs(message, isExpected));
    }

    /// <summary>Reports a failed state transition to listeners.</summary>
    public void FailStateEntry(string stateId, string message)
    {
        StateEntryFailed?.Invoke(this, new ClientStateEntryFailedEventArgs(stateId, message));
    }
}
