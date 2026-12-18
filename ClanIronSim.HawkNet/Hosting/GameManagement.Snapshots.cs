using System.Diagnostics;
using System.Text.Json;
using ClanIronSim.HawkNet;
using HawkNet.Backend;
using HawkNet.Core.Server;
using HawkNet.Game.GameState.Match;

namespace ClanIronSim.HawkNet.Hosting;

internal sealed record HostedGameSnapshot(int Version, Guid OwnerId, Guid InstanceId, DateTimeOffset SavedAt,
    GameInstanceKey Key, int SnapshotIntervalSeconds, GameHostConfig Config, string SimulationJson, MatchPhaseCheckpoint Phase,
    Dictionary<Guid, int>? Accounts = null);

public partial class GameManagement
{
    /// <inheritdoc/>
    public async Task SaveAsync(Guid instanceId, CancellationToken token = default)
    {
        await _gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_closed, this);
            if (!_games.TryGetValue(instanceId, out var game) || game.OwnerId != RequireSession().OwnerId
                || game.Launcher.ActiveHost is null || IsEnded(game.OwnerId, instanceId))
            {
                throw new InvalidOperationException("Select a running game you own.");
            }
            await SaveSnapshotAsync(game, token).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private string GameDirectory(Guid ownerId, Guid instanceId) =>
        Path.Combine(_runtimeDirectory, ownerId.ToString("N"), instanceId.ToString("N"));

    private bool IsEnded(Guid ownerId, Guid instanceId) =>
        File.Exists(Path.Combine(GameDirectory(ownerId, instanceId), "ended"));

    private void MarkEnded(Guid ownerId, Guid instanceId)
    {
        string path = Path.Combine(GameDirectory(ownerId, instanceId), "ended");
        using var marker = new FileStream(path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite);
        marker.Flush(true);
    }

    private HostedGameSnapshot ReadSnapshot(Guid ownerId, Guid instanceId, out bool previous)
    {
        string directory = GameDirectory(ownerId, instanceId);
        HostedGameSnapshot? selected = null;
        previous = false;
        foreach (string name in new[] { "snapshot.json", "snapshot.previous.json" })
        {
            string path = Path.Combine(directory, name);
            if (!File.Exists(path))
            {
                continue;
            }
            try
            {
                using var file = File.OpenRead(path);
                using var document = JsonDocument.Parse(file);
                // Rotation replaces both generations. Never downgrade a newer envelope in either slot.
                if (document.RootElement.TryGetProperty("Version", out var version)
                    && version.ValueKind == JsonValueKind.Number && version.GetDouble() > 1)
                {
                    throw new InvalidDataException("This snapshot requires a newer host version. Keep both saves until upgrade.");
                }
                if (selected is not null)
                {
                    continue;
                }
                var save = document.Deserialize<HostedGameSnapshot>();
                if (save is { Version: 1, Key: not null, Config: not null, Phase: not null, SnapshotIntervalSeconds: > 0 }
                    && save.OwnerId == ownerId && save.InstanceId == instanceId && HasValidPhase(save))
                {
                    var simulation = ClanIronSim.GameOverlord.RestoreSnapshot(save.SimulationJson);
                    if (simulation.World.Id == save.Key.WorldId && ServerConfiguration.Validate(save.Config).IsValid)
                    {
                        var ids = save.Accounts?.Values.ToArray() ?? [];
                        if (save.Accounts?.ContainsKey(Guid.Empty) == true || ids.Any(id => id <= 0)
                            || ids.Distinct().Count() != ids.Length)
                        {
                            continue;
                        }
                        // Pre-account saves cannot prove character ownership. Reserve every saved ID,
                        // including verified connections still waiting for their simulation entity.
                        int highest = simulation.Players.Profiles.Select(player => player.Id)
                            .Concat(simulation.Players.Runtimes.Select(runtime => runtime.PlayerId))
                            .Concat(ids).DefaultIfEmpty().Max();
                        var server = save.Config.Server;
                        int next = Math.Max(server.NextPlayerIdStart, checked(highest + 1));
                        if (next == int.MaxValue)
                        {
                            continue;
                        }
                        previous = name == "snapshot.previous.json";
                        selected = save with { Config = save.Config with { Server = server with { NextPlayerIdStart = next } } };
                    }
                }
            }
            catch (Exception ex) when (ex is JsonException or ArgumentException or InvalidOperationException or NullReferenceException or OverflowException)
            {
                Trace.TraceWarning("Invalid snapshot {0}: {1}", path, ex.Message);
            }
        }
        return selected ?? throw new InvalidDataException("No readable snapshot. Check game files before discarding.");
    }

    private static bool HasValidPhase(HostedGameSnapshot save)
    {
        // MatchState ignores empty phase names and substitutes defaults for an empty list.
        int count = save.Config.Match.Phases?.Count(phase => !string.IsNullOrWhiteSpace(phase.PhaseId)) ?? 0;
        if (count == 0)
        {
            count = new MatchSettings().Phases.Length;
        }
        return save.Phase.Index >= 0 && save.Phase.Index < count
            && save.Phase.Elapsed >= TimeSpan.Zero && save.Phase.Elapsed <= DateTime.UtcNow - DateTime.MinValue;
    }

    private async Task SavePeriodicallyAsync(HostedGame game)
    {
        var token = game.Lifetime.Token;
        var interval = TimeSpan.FromSeconds(game.SnapshotIntervalSeconds);
        try
        {
            while (!token.IsCancellationRequested)
            {
                var remaining = interval;
                while (remaining > TimeSpan.FromDays(30))
                {
                    await Task.Delay(TimeSpan.FromDays(30), token).ConfigureAwait(false);
                    remaining -= TimeSpan.FromDays(30);
                }
                await Task.Delay(remaining, token).ConfigureAwait(false);
                try
                {
                    await SaveSnapshotAsync(game, token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex)
                {
                    Trace.TraceWarning("Could not save game {0}: {1}", game.Id, ex.Message);
                }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
    }

    private async Task SaveSnapshotAsync(HostedGame game, CancellationToken token, bool preservePrevious = false)
    {
        await game.SaveGate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            var save = await CaptureAndWriteAsync(game, token, preservePrevious).ConfigureAwait(false);
            game.SaveStatus = new(save.SavedAt, null);
        }
        catch (Exception) when (!token.IsCancellationRequested)
        {
            game.SaveStatus = new(game.SaveStatus.SavedAt, "Snapshot failed. Check storage and retry.");
            throw;
        }
        finally
        {
            game.SaveGate.Release();
        }
    }

    private async Task<HostedGameSnapshot> CaptureAndWriteAsync(HostedGame game, CancellationToken token, bool preservePrevious)
    {
        HostedGameSnapshot? save = null;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(30));
        await game.Host.ExecutionScheduler.ScheduleAsync(_ =>
        {
            save = CaptureSnapshot(game);
            return Task.CompletedTask;
        }, deadline.Token).ConfigureAwait(false);
        await WriteSnapshotAsync(save!, token, preservePrevious).ConfigureAwait(false);
        return save!;
    }

    private static HostedGameSnapshot CaptureSnapshot(HostedGame game)
    {
        if (game.Host.ActiveGameState is not MatchState state || state.Match is not ClanIronSimMatch { Overlord: { } simulation }
            || state.IsComplete)
        {
            throw new InvalidOperationException("There is no active match to save.");
        }
        var now = DateTimeOffset.UtcNow;
        var phase = new MatchPhaseCheckpoint(state.ActivePhaseIndex, now.UtcDateTime - state.PhaseStartedAtUtc);
        var accounts = game.Host.Services.Get<ConnectionManager>().CaptureAccounts(out int nextId);
        var config = game.Config with { Server = game.Config.Server with { NextPlayerIdStart = nextId } };
        return new HostedGameSnapshot(1, game.OwnerId, game.Id, now, game.Key,
            game.SnapshotIntervalSeconds, config, simulation.CaptureSnapshot(), phase, accounts);
    }

    private async Task WriteSnapshotAsync(HostedGameSnapshot save, CancellationToken token, bool preservePrevious = false)
    {
        string directory = GameDirectory(save.OwnerId, save.InstanceId);
        string current = Path.Combine(directory, "snapshot.json");
        string temporary = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await JsonSerializer.SerializeAsync(stream, save, cancellationToken: token).ConfigureAwait(false);
                stream.Flush(true);
            }
            token.ThrowIfCancellationRequested();
            if (File.Exists(current))
            {
                File.Replace(temporary, current, preservePrevious ? null : Path.Combine(directory, "snapshot.previous.json"));
            }
            else
            {
                File.Move(temporary, current);
            }
        }
        finally
        {
            File.Delete(temporary);
        }
    }
    private sealed record SnapshotStatus(DateTimeOffset? SavedAt, string? Error);

    private sealed partial class HostedGame
    {
        internal volatile SnapshotStatus SaveStatus = new(null, null);
        internal SemaphoreSlim SaveGate { get; } = new(1, 1);
    }
}
