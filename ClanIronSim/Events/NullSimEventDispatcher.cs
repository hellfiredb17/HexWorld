namespace ClanIronSim.Events;

public sealed class NullSimEventDispatcher : ISimEventDispatcher
{
    public static readonly NullSimEventDispatcher Instance = new();

    private NullSimEventDispatcher()
    {
    }

    /// <summary>Discards the simulation event.</summary>
    public void Dispatch(SimEvent simEvent)
    {
    }
}
