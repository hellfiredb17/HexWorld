using HawkNet.CoreUx.Client.Services;

namespace HawkNet.CoreUx.Client.ViewModels;

public sealed class FoundServerViewModel
{
    /// <summary>Creates a server list entry from the discovered endpoint.</summary>
    public FoundServerViewModel(FoundServer server)
    {
        Host = server.Host;
        Port = server.Port;
        Name = server.Name;
    }

    public string Host { get; }

    public int Port { get; }

    public string Name { get; }

    public string EndpointText => $"{Host}:{Port}";
}
