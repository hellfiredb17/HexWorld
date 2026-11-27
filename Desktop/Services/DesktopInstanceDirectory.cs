using System.Diagnostics;
using System.Net;
using System.Threading.Channels;
using ClanIronSim.HawkNet;
using HawkNet.Backend;
using HawkNet.Core.Server;
using HawkNet.Game.GameState.Match;

namespace HawkNet.Desktop.Services;

internal sealed class DesktopInstanceDirectory
{
    private static readonly TimeSpan _heartbeatInterval = TimeSpan.FromSeconds(30);
    private readonly GameHost _host;
    private readonly IOperatorBackend _backend;
    private readonly ConnectionManager _connections;
    private readonly Channel<Snapshot> _updates = Channel.CreateBounded<Snapshot>(
        new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });
    private readonly Task<ResponseStatus> _worker;
    private ClanIronSimMatch? _lastMatch;
    private long _generation;
    private long _lastCapture;

    internal DesktopInstanceDirectory(GameHost host, IOperatorBackend backend)
    {
        _host = host;
        _backend = backend;
        _connections = host.Services.Get<ConnectionManager>();
        _worker = PublishAsync();
        _host.UpdateLoop.PostUpdate += Capture;
        AppDomain.CurrentDomain.ProcessExit += OnProcessExit;
    }

    internal Task<ResponseStatus> CloseAsync()
    {
        AppDomain.CurrentDomain.ProcessExit -= OnProcessExit;
        _host.UpdateLoop.PostUpdate -= Capture;
        _updates.Writer.TryComplete();
        return _worker;
    }

    private void OnProcessExit(object? sender, EventArgs args)
    {
        // This host lives in the exiting process. A hard kill falls back to heartbeat expiry.
        try
        {
            Report(CloseAsync().WaitAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult());
        }
        catch (Exception ex)
        {
            Trace.TraceWarning("Could not close the instance directory before exit: {0}", ex.Message);
        }
    }

    private void Capture(float deltaTime)
    {
        var match = (_host.ActiveGameState as MatchState)?.Match as ClanIronSimMatch;
        var world = match?.Overlord?.World;
        var endpoint = _connections.ListenEndPoint;
        if (_host.LifecycleState != GameHostLifecycleState.Running)
        {
            return;
        }
        if (world is null || endpoint is null)
        {
            if (_lastMatch is not null)
            {
                _lastMatch = null;
                _updates.Writer.TryWrite(new Snapshot(null, _generation, 0));
            }
            return;
        }
        if (!ReferenceEquals(match, _lastMatch))
        {
            _lastMatch = match;
            _generation++;
        }
        else if (Stopwatch.GetElapsedTime(_lastCapture) < _heartbeatInterval)
        {
            return;
        }
        _lastCapture = Stopwatch.GetTimestamp();
        string host = endpoint.Address.Equals(IPAddress.Any) || endpoint.Address.Equals(IPAddress.IPv6Any)
            ? Environment.MachineName : endpoint.Address.ToString();
        string name = string.IsNullOrWhiteSpace(world.Name) ? world.Id : world.Name;
        var key = new GameInstanceKey(world.Id, name, host, endpoint.Port, _host.Config.Networking.Protocol.ToString().ToLowerInvariant());
        _updates.Writer.TryWrite(new Snapshot(key, _generation, _connections.SessionCount));
    }

    private async Task<ResponseStatus> PublishAsync()
    {
        Snapshot? previous = null;
        bool registered = false;
        await foreach (var current in _updates.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            if (previous?.Key is { } oldKey && (current.Key != oldKey || current.Generation != previous.Generation))
            {
                Report(await RemoveAsync(oldKey).ConfigureAwait(false));
                previous = null;
                registered = false;
            }
            if (current.Key is not { } key)
            {
                continue;
            }
            previous = current;
            if (!registered)
            {
                var result = await _backend.RegisterInstanceAsync(key.WorldId, key.ServerName, key.Host,
                    key.Port, key.Transport, _host.Config.Server.MaxPlayers, CancellationToken.None).ConfigureAwait(false);
                Report(result);
                registered = result.Success;
                if (!registered)
                {
                    continue;
                }
            }
            var heartbeat = await _backend.HeartbeatInstanceAsync(key, current.Players, CancellationToken.None).ConfigureAwait(false);
            Report(heartbeat);
            registered = heartbeat.Success;
        }
        return previous?.Key is { } lastKey ? await RemoveAsync(lastKey).ConfigureAwait(false) : new(true, string.Empty);
    }

    private Task<ResponseStatus> RemoveAsync(GameInstanceKey key)
    {
        return _backend.UnregisterInstanceAsync(key.WorldId, key.ServerName, key.Host, key.Port, key.Transport, CancellationToken.None);
    }

    private static void Report(ResponseStatus result)
    {
        if (!result.Success)
        {
            Trace.TraceWarning("Game instance directory: {0}", result.ErrorMessage);
        }
    }

    private sealed record Snapshot(GameInstanceKey? Key, long Generation, int Players);
}
