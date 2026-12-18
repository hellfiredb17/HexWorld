namespace HawkNet.Backend;

public interface IGameTicketSession
{
    /// <summary>Issues a short-lived single-use proof for the selected game.</summary>
    Task<Guid> IssueGameTicketAsync(Guid instanceId, CancellationToken token);

    /// <summary>Redeems a proof as the host and returns the verified player account, or null on rejection.</summary>
    Task<Guid?> ConsumeGameTicketAsync(Guid instanceId, Guid ticket, CancellationToken token);
}
