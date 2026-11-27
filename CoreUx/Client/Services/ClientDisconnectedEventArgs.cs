namespace HawkNet.CoreUx.Client.Services;

public sealed class ClientDisconnectedEventArgs : EventArgs
{
    /// <summary>Captures the disconnect reason and whether the disconnect was expected.</summary>
    public ClientDisconnectedEventArgs(string message, bool isExpected)
    {
        Message = message;
        IsExpected = isExpected;
    }

    public string Message { get; }

    public bool IsExpected { get; }
}
