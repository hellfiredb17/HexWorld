namespace HawkNet.CoreUx.Client.Services;

public interface IClientAdmissionRuntime
{
    /// <summary>Returns zero when ready or the one-based queue position. Throws on initialization failure.</summary>
    Task<int> GetQueuePositionAsync(CancellationToken token);
}
