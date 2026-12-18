using HawkNet.Core.Server;

namespace HawkNet.CoreUx.Client.Services;

public sealed record FoundServer
{
    public Guid? InstanceId { get; init; }

    public TransportProtocol? Protocol { get; init; }

    public string Host { get; init; } = "127.0.0.1";

    public int Port { get; init; } = 7777;

    public string Name { get; init; } = "HawkNet Server";
}
