using System.Diagnostics;

namespace HawkNet.Core.UI;

/// <summary>Coordinates one UI root. Call from the host UI synchronization context.</summary>
public sealed class ViewStagehand : IViewStagehand
{
    private readonly IViewHost _host;
    private readonly ViewMap _map;
    private readonly IReadOnlyDictionary<string, ViewActionHandler> _handlers;
    private readonly List<ViewEntry> _stack = new();
    private readonly HashSet<Task> _work = new();
    private readonly Stopwatch _displayTime = new();
    private long _actionVersion;
    private PendingOpen? _pending;
    private long _nextId;
    private bool _committing;
    private Task? _shutdown;

    public event EventHandler? StackChanged;
    public event EventHandler<Exception>? TransitionFailed;

    public int StackCount => _stack.Count;
    public IView? TopView => Top?.View;
    private ViewEntry? Top => _stack.LastOrDefault();

    /// <summary>Validates the supplied feature documents together before navigation starts.</summary>
    public ViewStagehand(IViewHost host, IEnumerable<string> featureDocuments,
        IReadOnlyDictionary<string, ViewActionHandler>? handlers = null)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _handlers = handlers ?? new Dictionary<string, ViewActionHandler>();
        _map = new ViewMap(featureDocuments, _handlers);
    }

    /// <inheritdoc/>
    public IReadOnlyList<ViewEntry> GetStackSnapshot() => _stack.ToArray();

    /// <inheritdoc/>
    public Task StartAsync(string entryPoint, CancellationToken cancellationToken = default)
    {
        if (Top != null)
        {
            throw new InvalidOperationException("The root is already active.");
        }

        return ExecuteAsync(_map.Resolve(null, entryPoint), null, cancellationToken);
    }

    /// <inheritdoc/>
    public Task DispatchAsync(string actionId, CancellationToken cancellationToken = default)
    {
        return DispatchAsync(actionId, null, cancellationToken);
    }

    /// <inheritdoc/>
    public Task DispatchAsync(string actionId, object? payload, CancellationToken cancellationToken = default)
    {
        var source = Top ?? throw new InvalidOperationException("Start a flow before dispatching actions.");
        CheckAccess(cancellationToken);
        var instruction = _map.Resolve(source.ViewId, actionId);
        ++_actionVersion;
        if (instruction.Operation is Operation.Run or Operation.Stay)
        {
            CancelPending();
        }

        return ExecuteAsync(instruction, payload, cancellationToken);
    }

    /// <inheritdoc/>
    public Task ClearStackExceptTopAsync(CancellationToken cancellationToken = default)
    {
        CheckAccess(cancellationToken);
        CancelPending();
        var covered = _stack.Take(Math.Max(0, StackCount - 1)).Reverse().ToArray();
        if (covered.Length == 0)
        {
            return Task.CompletedTask;
        }

        _stack.RemoveRange(0, covered.Length);
        _committing = true;
        try
        {
            var release = Task.WhenAll(covered.Select(RemoveCoveredAsync));
            _ = ObserveAsync(release);
            StackChanged?.Invoke(this, EventArgs.Empty);
            return release;
        }
        finally
        {
            _committing = false;
        }
    }

    /// <inheritdoc/>
    public Task ShutdownAsync()
    {
        if (_shutdown != null)
        {
            return _shutdown;
        }

        CheckAccess(default);
        _shutdown = Task.CompletedTask;
        CancelPending();
        var previous = Top;
        var releases = _work.ToList();
        if (previous != null)
        {
            var exit = _host.BeginTransition(previous, null, true);
            previous.View.OnUnfocus();
            var covered = _stack.Take(StackCount - 1).Reverse().ToArray();
            _stack.Clear();
            releases.Add(CloseAsync(previous.View, exit));
            releases.AddRange(covered.Select(RemoveCoveredAsync));
            StackChanged?.Invoke(this, EventArgs.Empty);
        }

        return _shutdown = Task.WhenAll(releases);
    }

    private Task ExecuteAsync(Instruction step, object? payload, CancellationToken token)
    {
        CheckAccess(token);
        if (step.Operation == Operation.Run)
        {
            return RunHandlerAsync(step, payload, token);
        }
        if (step.Operation == Operation.Stay)
        {
            return Task.CompletedTask;
        }
        if (step.Operation == Operation.ClearStackExceptTop)
        {
            return ClearStackExceptTopAsync(token);
        }

        if (step.Destination == null)
        {
            var kind = step.Operation == Operation.CloseModal ? ViewKind.Modal : ViewKind.Page;
            if (Top?.Kind != kind || StackCount < 2)
            {
                throw new InvalidOperationException($"Cannot apply {step.Operation} to the current stack.");
            }
        }

        if (_pending != null && _pending.Step == step && Equals(_pending.Payload, payload)
            && !_pending.Source.IsCancellationRequested)
        {
            return _pending.Completion.Task;
        }

        CancelPending();
        var request = new PendingOpen(step, payload, CancellationTokenSource.CreateLinkedTokenSource(token));
        _pending = request;
        _ = ObserveAsync(PrepareAsync(request));
        return request.Completion.Task;
    }

    private async Task RunHandlerAsync(Instruction step, object? payload, CancellationToken token)
    {
        long version = _actionVersion;
        var owner = Top;
        var result = await _handlers[step.Destination!](payload, token);
        token.ThrowIfCancellationRequested();
        if (_shutdown != null || version != _actionVersion || !ReferenceEquals(owner, Top))
        {
            return;
        }

        if (!step.Branches!.TryGetValue(result.Outcome, out var next))
        {
            throw new InvalidOperationException($"Handler '{step.Destination}' returned unmapped outcome '{result.Outcome}'.");
        }

        await ExecuteAsync(next, result.Payload, token);
    }

    private async Task PrepareAsync(PendingOpen request)
    {
        IView? view = null;
        var token = request.Source.Token;
        try
        {
            if (request.Step.Destination is not string id)
            {
                await WaitForDisplayAsync(token);
                token.ThrowIfCancellationRequested();
                Commit(_stack[StackCount - 2], true, false);
                request.Completion.TrySetResult(true);
                return;
            }

            view = await _host.LoadViewAsync(id, token);
            token.ThrowIfCancellationRequested();
            await view.BeforeOpenAsync(request.Payload, token);
            token.ThrowIfCancellationRequested();
            await WaitForDisplayAsync(token);
            token.ThrowIfCancellationRequested();
            var operation = request.Step.Operation;
            var kind = operation == Operation.OpenModal ? ViewKind.Modal : ViewKind.Page;
            var entry = new ViewEntry(++_nextId, id, kind, view);
            Commit(entry, operation == Operation.ReplacePage && Top != null, true);
            request.Completion.TrySetResult(true);
        }
        catch (Exception error)
        {
            try
            {
                if (view != null && !ReferenceEquals(TopView, view))
                {
                    await _host.ReleaseViewAsync(view);
                }
            }
            catch (Exception cleanupError)
            {
                request.Completion.TrySetException(new AggregateException(error, cleanupError));
                return;
            }

            if (error is OperationCanceledException && token.IsCancellationRequested)
            {
                request.Completion.TrySetCanceled(token);
            }
            else
            {
                request.Completion.TrySetException(error);
            }
        }
        finally
        {
            if (_pending == request)
            {
                _pending = null;
            }

            request.Source.Dispose();
        }
    }

    private Task WaitForDisplayAsync(CancellationToken token)
    {
        long remaining = Top is { } top ? _map.MinimumDisplayMilliseconds(top.ViewId) - _displayTime.ElapsedMilliseconds : 0;
        return remaining > 0 ? Task.Delay((int)remaining, token) : Task.CompletedTask;
    }

    private void Commit(ViewEntry current, bool removePrevious, bool addCurrent)
    {
        _committing = true;
        try
        {
            var previous = Top;
            var animation = _host.BeginTransition(previous, current, removePrevious);
            _displayTime.Restart();
            if (removePrevious)
            {
                _stack.RemoveAt(StackCount - 1);
            }

            if (addCurrent)
            {
                _stack.Add(current);
            }

            previous?.View.OnUnfocus();
            if (removePrevious)
            {
                _ = ObserveAsync(CloseAsync(previous!.View, animation));
            }
            else
            {
                _ = ObserveAsync(animation);
            }

            current.View.OnFocus();
            StackChanged?.Invoke(this, EventArgs.Empty);
        }
        finally
        {
            _committing = false;
        }
    }

    private Task RemoveCoveredAsync(ViewEntry entry) => CloseAsync(entry.View, Task.CompletedTask);

    private async Task CloseAsync(IView view, Task exit)
    {
        try
        {
            view.OnClosing();
            await exit;
        }
        finally
        {
            try
            {
                view.OnClosed();
            }
            finally
            {
                await _host.ReleaseViewAsync(view);
            }
        }
    }

    private async Task ObserveAsync(Task work)
    {
        _work.Add(work);
        try
        {
            await work;
        }
        catch (Exception error)
        {
            TransitionFailed?.Invoke(this, error);
        }
        finally
        {
            _work.Remove(work);
        }
    }

    private void CancelPending()
    {
        var request = _pending;
        _pending = null;
        request?.Source.Cancel();
    }

    private void CheckAccess(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (_shutdown != null)
        {
            throw new ObjectDisposedException(nameof(ViewStagehand));
        }

        if (_committing)
        {
            throw new InvalidOperationException("A focus handoff is already in progress.");
        }
    }

    private sealed record PendingOpen(Instruction Step, object? Payload, CancellationTokenSource Source)
    {
        internal TaskCompletionSource<bool> Completion { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
