namespace HawkNet.CoreUx.Common.Services;

public sealed class LoadingTransitionRequest
{
    /// <summary>Associates a configured transition with its readiness callback.</summary>
    public LoadingTransitionRequest(
        string transitionKey,
        Func<CancellationToken, Task> waitForReadyAsync)
    {
        TransitionKey = transitionKey;
        WaitForReadyAsync = waitForReadyAsync;
    }

    public string TransitionKey { get; }

    public Func<CancellationToken, Task> WaitForReadyAsync { get; }
}
