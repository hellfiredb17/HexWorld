namespace HawkNet.CoreUx.Client.Services;

public sealed class ClientStateChangedEventArgs : EventArgs
{
    /// <summary>Identifies the state the client has entered.</summary>
    public ClientStateChangedEventArgs(string stateId)
    {
        StateId = stateId;
    }

    public string StateId { get; }
}
