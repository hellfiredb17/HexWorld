namespace HawkNet.Core.Server;

public partial interface IGameManagement
{
    /// <summary>Permanently ends the specified local game owned by the signed-in operator and closes its registration.</summary>
    Task EndAsync(Guid instanceId, CancellationToken token = default);
}
