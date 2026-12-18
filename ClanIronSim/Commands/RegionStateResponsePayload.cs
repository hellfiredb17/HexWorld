namespace ClanIronSim.Commands;

public sealed class RegionStateResponsePayload
{
    public string WorldId { get; set; } = string.Empty;
    public string RegionId { get; set; } = string.Empty;

    public List<SimInteractableState> Interactables { get; set; } = new();
}
