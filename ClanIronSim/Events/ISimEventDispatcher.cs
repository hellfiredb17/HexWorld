namespace ClanIronSim.Events;

public interface ISimEventDispatcher
{
    /// <summary>Delivers a simulation event to the dispatcher.</summary>
    void Dispatch(SimEvent simEvent);
}
