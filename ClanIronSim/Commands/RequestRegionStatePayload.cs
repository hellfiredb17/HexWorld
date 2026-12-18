namespace ClanIronSim.Commands;

public sealed class RequestRegionStatePayload
{
    public bool UseDefaultRegion { get; set; }
    public string RegionId { get; set; } = string.Empty;
}
