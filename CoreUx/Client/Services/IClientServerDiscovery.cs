using HawkNet.Core.Server;

namespace HawkNet.CoreUx.Client.Services;

public interface IClientServerDiscovery
{
    /// <summary>Returns servers discovered on the requested port.</summary>
    Task<IReadOnlyList<FoundServer>> SearchAsync(int port, CancellationToken token = default);
	/// <summary>Returns servers discovered on the requested port.</summary>
	Task<IReadOnlyList<FoundServer>> SearchAsync(int port, TransportProtocol protocol, CancellationToken token = default);
}
