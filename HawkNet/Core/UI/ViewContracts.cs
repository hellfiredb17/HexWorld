namespace HawkNet.Core.UI;

public sealed record ViewActionResult(string Outcome, object? Payload = null);

/// <summary>Runs an application operation and returns its mapped outcome.</summary>
public delegate Task<ViewActionResult> ViewActionHandler(object? payload, CancellationToken cancellationToken);

public enum ViewKind
{
    Page,
    Modal
}

public sealed record ViewEntry(long InstanceId, string ViewId, ViewKind Kind, IView View);

public interface IView
{
    /// <summary>Prepares this opening while the previous view retains input.</summary>
    Task BeforeOpenAsync(object? payload, CancellationToken cancellationToken);

    /// <summary>Signals that this instance owns input.</summary>
    void OnFocus();

    /// <summary>Signals that this instance has lost input.</summary>
    void OnUnfocus();

    /// <summary>Stops ongoing work when removal commits.</summary>
    void OnClosing();

    /// <summary>Completes cleanup after the visual exit.</summary>
    void OnClosed();
}

public interface IViewHost
{
    /// <summary>Creates a distinct, initially hidden view for this opening.</summary>
    Task<IView> LoadViewAsync(string viewId, CancellationToken cancellationToken);

    /// <summary>Transfers native input immediately and returns the visual completion task.
    /// A synchronous exception leaves the previous presentation intact.</summary>
    Task BeginTransition(ViewEntry? previous, ViewEntry? current, bool removePrevious);

    /// <summary>Releases resources belonging to one view instance.</summary>
    Task ReleaseViewAsync(IView view);
}

public interface IViewStagehand
{
    int StackCount { get; }
    IView? TopView { get; }
    event EventHandler? StackChanged;

    /// <summary>Returns committed entries in bottom-to-top order.</summary>
    IReadOnlyList<ViewEntry> GetStackSnapshot();

    /// <summary>Opens the initial page from the selected entry point.</summary>
    Task StartAsync(string entryPoint, CancellationToken cancellationToken = default);

    /// <summary>Executes the focused view's action without a payload.</summary>
    Task DispatchAsync(string actionId, CancellationToken cancellationToken = default);

    /// <summary>Executes the focused view's action with per-opening data.</summary>
    Task DispatchAsync(string actionId, object? payload, CancellationToken cancellationToken = default);

    /// <summary>Releases covered entries while retaining the current input owner.</summary>
    Task ClearStackExceptTopAsync(CancellationToken cancellationToken = default);

    /// <summary>Releases open views and waits for pending work to finish.</summary>
    Task ShutdownAsync();
}
