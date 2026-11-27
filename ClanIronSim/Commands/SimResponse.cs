namespace ClanIronSim.Commands;

public sealed class SimResponse
{
    public SimResponseType Type { get; set; } = SimResponseType.SimEmpty;

    public SimEmptyResponsePayload? SimEmpty { get; set; }

    public RegionStateResponsePayload? RegionState { get; set; }

    public SimFailureResponsePayload? Failure { get; set; }

    /// <summary>Creates an empty simulation response.</summary>
    public static SimResponse Empty()
    {
        return new SimResponse
        {
            Type = SimResponseType.SimEmpty,
            SimEmpty = new SimEmptyResponsePayload()
        };
    }

    /// <summary>Creates a failure response carrying the supplied reason.</summary>
    public static SimResponse Failed(string reason)
    {
        return new SimResponse
        {
            Type = SimResponseType.Failed,
            Failure = new SimFailureResponsePayload
            {
                Reason = reason ?? string.Empty
            }
        };
    }
}
