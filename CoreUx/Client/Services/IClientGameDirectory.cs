using HawkNet.Backend;

namespace HawkNet.CoreUx.Client.Services;

public interface IClientGameDirectory
{
    IPlayerSession Player { get; }

    /// <summary>Returns available games, including reserved slots when signed in.</summary>
    Task<IReadOnlyList<FoundServer>> FindGamesAsync(CancellationToken token);
}
