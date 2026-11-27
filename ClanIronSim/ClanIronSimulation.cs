namespace ClanIronSim;

public sealed class ClanIronSimulation
{
    /// <summary>Initializes a simulation with its runtime options.</summary>
    public ClanIronSimulation()
        : this(new ClanIronSimulationOptions())
    {
    }

    /// <summary>Initializes a simulation with its runtime options.</summary>
    public ClanIronSimulation(ClanIronSimulationOptions options)
    {
        Options = options ?? throw new ArgumentNullException(nameof(options));
    }

    public ClanIronSimulationOptions Options { get; }
}
