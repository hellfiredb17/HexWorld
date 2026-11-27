namespace ClanIronSim.Entity.Movement;

public interface INavigatorMovementRuntimeBehavior
{
    /// <summary>Advances the navigator toward its current waypoint for one time step.</summary>
    void Update(NavigatorEntity navigator, float deltaTime);
}
