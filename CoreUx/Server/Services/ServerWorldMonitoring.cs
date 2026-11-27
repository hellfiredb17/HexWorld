using HawkNet.Core.Server;
using HawkNet.CoreUx.Client.World;

namespace HawkNet.CoreUx.Server.Services;

/// <summary>Identifies a region by its stable ID and display name.</summary>
public sealed record WorldRegionDescriptor(string Id, string DisplayName);

public sealed record WorldEntityDelta
{
    public string RegionId { get; init; } = string.Empty;
    public long Revision { get; init; }
    public IReadOnlyList<WorldEntitySnapshot> AddedOrUpdated { get; init; } = Array.Empty<WorldEntitySnapshot>();
    public IReadOnlyList<string> RemovedIds { get; init; } = Array.Empty<string>();
}

public interface IServerWorldMonitorProvider
{
    /// <summary>Lists the regions available for world monitoring on this host.</summary>
    IReadOnlyList<WorldRegionDescriptor> GetRegions(GameHost host);
    /// <summary>Returns a snapshot of the requested region when monitoring data is available.</summary>
    WorldSnapshot? Capture(GameHost host, string? regionId = null);
}

/// <summary>Associates a server inspector's navigation entry with its view model.</summary>
public sealed record ServerInspectorContribution(string Id, string Title, object ViewModel);

public interface IServerInspectorProvider
{
    /// <summary>Returns the inspectors available for the supplied server host.</summary>
    IEnumerable<ServerInspectorContribution> CreateInspectors(GameHost host);
}
