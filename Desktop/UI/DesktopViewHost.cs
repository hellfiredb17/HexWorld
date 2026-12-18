using Avalonia.Controls;
using HawkNet.Core.UI;

namespace HawkNet.Desktop.UI;

internal sealed class DesktopViewHost(Func<string, Control> resolve, Window window, Control home,
    IReadOnlyDictionary<string, Func<Control>> tools) : IViewHost
{
    /// <inheritdoc/>
    public Task<IView> LoadViewAsync(string viewId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var view = tools.TryGetValue(viewId, out var create)
            ? new DesktopView(create(), true)
            : new DesktopView(resolve(viewId), false);
        return Task.FromResult<IView>(view);
    }

    /// <inheritdoc/>
    public Task BeginTransition(ViewEntry? previous, ViewEntry? current, bool removePrevious)
    {
        if (previous?.View is DesktopView outgoing)
        {
            outgoing.Control.IsVisible = false;
        }

        if (current?.View is DesktopView incoming)
        {
            incoming.Control.IsVisible = true;
            window.Content = incoming.IsTool ? incoming.Control : home;
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task ReleaseViewAsync(IView view)
    {
        return Task.CompletedTask;
    }

    private sealed record DesktopView(Control Control, bool IsTool) : IView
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
