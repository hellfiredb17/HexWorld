using HawkNet.Core.Server;

namespace ClanIronSim.HawkNet.Hosting;

public partial class GameManagement
{
    /// <inheritdoc/>
    public async Task DiscardAsync(Guid instanceId, CancellationToken token = default)
    {
        await _gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_closed, this);
            var session = RequireSession();
            var owner = session.OwnerId;
            string directory = GameDirectory(owner, instanceId);
            if (_games.ContainsKey(instanceId) || !Directory.Exists(directory))
            {
                throw new InvalidOperationException("Only an interrupted game you own can be discarded.");
            }
            using var lease = OpenLease(directory);
            string pending = Path.Combine(directory, "discard.pending");
            if (!File.Exists(pending) && IsEnded(owner, instanceId))
            {
                throw new InvalidOperationException("This game has already ended.");
            }
            using (var marker = new FileStream(pending, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None))
            {
                marker.Flush(true);
            }
            MarkEnded(owner, instanceId);
            try
            {
                File.Delete(Path.Combine(directory, "snapshot.previous.json"));
                File.Delete(Path.Combine(directory, "snapshot.json"));
                var rows = await session.ListRunningInstancesAsync(token).ConfigureAwait(false);
                if (rows.FirstOrDefault(row => row.Id == instanceId) is { } stale)
                {
                    var key = new global::HawkNet.Backend.GameInstanceKey(stale.WorldId, stale.ServerName, stale.Host, stale.Port, stale.Transport);
                    EnsureSuccess(await session.UnregisterAsync(instanceId, key, token).ConfigureAwait(false));
                }
                File.Delete(pending);
            }
            catch (Exception ex) when (!token.IsCancellationRequested && ex is not global::HawkNet.Backend.OperatorSignInRequiredException)
            {
                throw new InvalidOperationException("Game marked for discard. Retry to finish file and directory cleanup.", ex);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Lists interrupted games, including unreadable saves, for the current owner.</summary>
    public async Task<IReadOnlyList<InterruptedGame>> ListInterruptedAsync(CancellationToken token = default)
    {
        await _gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            var owner = RequireSession().OwnerId;
            var root = Path.Combine(_runtimeDirectory, owner.ToString("N"));
            var rows = new List<InterruptedGame>();
            if (Directory.Exists(root))
            {
                foreach (var directory in Directory.EnumerateDirectories(root))
                {
                    token.ThrowIfCancellationRequested();
                    if (!Guid.TryParseExact(Path.GetFileName(directory), "N", out var id) || _games.ContainsKey(id))
                    {
                        continue;
                    }
                    try
                    {
                        using var lease = OpenLease(directory);
                        if (File.Exists(Path.Combine(directory, "discard.pending")))
                        {
                            rows.Add(new(id, id.ToString(), null, "Discard pending. Retry discard to finish cleanup."));
                            continue;
                        }
                        if (!IsEnded(owner, id) && (File.Exists(Path.Combine(directory, "snapshot.json"))
                            || File.Exists(Path.Combine(directory, "snapshot.previous.json"))))
                        {
                            try
                            {
                                var save = ReadSnapshot(owner, id, out bool previous);
                                rows.Add(new(id, save.Key.ServerName, save.SavedAt,
                                    previous ? "Latest save unavailable. Using previous snapshot." : null));
                            }
                            catch (InvalidDataException ex)
                            {
                                rows.Add(new(id, id.ToString(), null, ex.Message));
                            }
                            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                            {
                                rows.Add(new(id, id.ToString(), null, "No readable snapshot. Check game files before discarding."));
                            }
                        }
                    }
                    catch (Exception ex) when (ex is IOException or InvalidDataException)
                    {
                        // Another process owns this game, or it has no readable checkpoint.
                    }
                }
            }
            return rows.OrderByDescending(row => row.SavedAt).ToArray();
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Resumes a saved game while holding exclusive ownership of its runtime directory.</summary>
    public async Task RecoverAsync(Guid instanceId, CancellationToken token = default)
    {
        await _gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_closed, this);
            var session = RequireSession();
            var directory = GameDirectory(session.OwnerId, instanceId);
            if (!Directory.Exists(directory) || _games.ContainsKey(instanceId))
            {
                throw new InvalidOperationException("Game unavailable for recovery.");
            }
            var lease = OpenLease(directory);
            try
            {
                if (IsEnded(session.OwnerId, instanceId) || File.Exists(Path.Combine(directory, "discard.pending")))
                {
                    throw new InvalidOperationException("This game has ended.");
                }
                var save = ReadSnapshot(session.OwnerId, instanceId, out bool previous);
                var config = save.Config;
                var profile = ServerConfiguration.Load(_serverConfigPath);
                config = config with
                {
                    Server = config.Server with { DirectoryHeartbeatSeconds = profile.Server.DirectoryHeartbeatSeconds }
                };
                if (_useProfileNetwork)
                {
                    config = config with
                    {
                        Networking = profile.Networking,
                        Server = config.Server with
                        {
                            Host = profile.Server.Host,
                            Port = profile.Server.Port,
                            AdvertisedHost = profile.Server.AdvertisedHost,
                            AllowedIPs = profile.Server.AllowedIPs
                        }
                    };
                }
                var rows = await session.ListRunningInstancesAsync(token).ConfigureAwait(false);
                var stale = rows.FirstOrDefault(row => row.Id == instanceId);
                var key = save.Key;
                if (stale is not null)
                {
                    key = new global::HawkNet.Backend.GameInstanceKey(stale.WorldId, stale.ServerName, stale.Host, stale.Port, stale.Transport);
                }
                EnsureSuccess(await session.UnregisterAsync(instanceId, key, token).ConfigureAwait(false));
                await StartGameAsync(instanceId, save.Key.ServerName, save.SnapshotIntervalSeconds, session,
                    config, token, save, preservePrevious: previous).ConfigureAwait(false);
                _games[instanceId].Lease = lease;
            }
            catch
            {
                lease.Dispose();
                throw;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private static FileStream OpenLease(string directory) =>
        new(Path.Combine(directory, "host.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
}
