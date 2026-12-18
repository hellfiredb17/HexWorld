using HawkNet.Core.Server;
using HawkNet.CoreUx.Client.Services;

namespace HawkNet.CoreUx.Client.ViewModels;

public sealed class FoundServerViewModel
{
    public Guid? InstanceId { get; }

    public TransportProtocol? Protocol { get; }

    public string Host { get; }

    public int Port { get; }

    public string Name { get; }

    public string EndpointText => $"{Host}:{Port}";

    /// <summary>Creates a server list entry from the discovered endpoint.</summary>
    public FoundServerViewModel(FoundServer server)
    {
        InstanceId = server.InstanceId;
        Protocol = server.Protocol;
        Host = server.Host;
        Port = server.Port;
        Name = server.Name;
    }
}
