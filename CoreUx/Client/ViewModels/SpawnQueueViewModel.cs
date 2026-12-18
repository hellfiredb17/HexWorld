using HawkNet.Core.UI;
using HawkNet.CoreUx.Client.Services;
using HawkNet.CoreUx.Common.Infrastructure;

namespace HawkNet.CoreUx.Client.ViewModels;

/// <summary>Holds the connection outside gameplay until the server assigns a character.</summary>
public sealed class SpawnQueueViewModel : ObservableObject, IViewHost, IDisposable
{
    private readonly CancellationTokenSource _lifetime = new();
    private readonly ViewStagehand _navigation;
    private string _status = "Checking for an open spawn tile…";
    private string? _page;

    public AsyncRelayCommand CancelCommand { get; }
    internal bool IsLeaving => _page == "ConnectionSetup";
    internal bool IsDisposed { get; private set; }
    public string Status
    {
        get => _status;
        private set => SetProperty(ref _status, value);
    }

    internal SpawnQueueViewModel()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Config", "client-admission.json");
        _navigation = new ViewStagehand(this, [File.ReadAllText(path)]);
        CancelCommand = new AsyncRelayCommand(CancelAsync, () => _page == "Waiting");
    }

    internal async Task<bool> WaitAsync(IClientAdmissionRuntime runtime)
    {
        var token = _lifetime.Token;
        await _navigation.StartAsync("Join", token);
        while (_page == "Waiting")
        {
            using var request = CancellationTokenSource.CreateLinkedTokenSource(token);
            request.CancelAfter(TimeSpan.FromSeconds(10));
            int position = await runtime.GetQueuePositionAsync(request.Token).WaitAsync(request.Token);
            token.ThrowIfCancellationRequested();
            if (position < 0)
            {
                throw new InvalidDataException("The server could not assign a character.");
            }
            if (position == 0)
            {
                await _navigation.DispatchAsync("Ready", token);
                break;
            }
            Status = $"Waiting for an open spawn tile. Your position in line is {position}.";
            await Task.Delay(500, token);
        }
        return _page == "Match";
    }

    /// <inheritdoc/>
    public Task<IView> LoadViewAsync(string viewId, CancellationToken cancellationToken)
    {
        return Task.FromResult<IView>(new Page());
    }

    /// <inheritdoc/>
    public Task BeginTransition(ViewEntry? previous, ViewEntry? current, bool removePrevious)
    {
        _page = current?.ViewId;
        CancelCommand.RaiseCanExecuteChanged();
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task ReleaseViewAsync(IView view) => Task.CompletedTask;

    /// <summary>Stops outstanding admission checks when leaving the waiting screen.</summary>
    public void Dispose()
    {
        if (IsDisposed)
        {
            return;
        }
        IsDisposed = true;
        _lifetime.Cancel();
        _ = _navigation.ShutdownAsync();
        _lifetime.Dispose();
    }

    private async Task CancelAsync(CancellationToken token)
    {
        await _navigation.DispatchAsync("Cancel", token);
        if (IsLeaving)
        {
            _lifetime.Cancel();
        }
    }

    private sealed class Page : IView
    {
        /// <inheritdoc/>
        public Task BeforeOpenAsync(object? payload, CancellationToken cancellationToken) => Task.CompletedTask;
        /// <inheritdoc/>
        public void OnFocus() { }
        /// <inheritdoc/>
        public void OnUnfocus() { }
        /// <inheritdoc/>
        public void OnClosing() { }
        /// <inheritdoc/>
        public void OnClosed() { }
    }
}
