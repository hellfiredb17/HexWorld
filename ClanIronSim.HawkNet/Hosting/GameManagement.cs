using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using ClanIronSim.HawkNet;
using HawkNet.Backend;
using HawkNet.Core.Server;
using HawkNet.Game.GameState.Match;

namespace ClanIronSim.HawkNet.Hosting;

public partial class GameManagement : IGameManagement
{
    private readonly Func<IOperatorSession?> _getSession;
    private readonly string _serverConfigPath;
    private readonly string _runtimeDirectory;
    private readonly bool _useProfileNetwork;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<Guid, HostedGame> _games = new();
    private bool _closed;
    private volatile int _runningCount;

    /// <inheritdoc/>
    public bool HasRunningGames => _runningCount > 0;

    /// <summary>Uses the current operator session and a separate runtime directory for each game.</summary>
    public GameManagement(Func<IOperatorSession?> getSession, string serverConfigPath, string runtimeDirectory, bool useProfileNetwork = false)
    {
        _getSession = getSession;
        _serverConfigPath = Path.GetFullPath(serverConfigPath);
        _runtimeDirectory = Path.GetFullPath(runtimeDirectory);
        _useProfileNetwork = useProfileNetwork;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<LocalGame>> ListLocalAsync(CancellationToken token = default)
    {
        await _gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            var owner = RequireSession().OwnerId;
            var rows = new List<LocalGame>();
            foreach (var game in _games.Values.Where(game => game.OwnerId == owner))
            {
                var active = game.Launcher.ActiveHost;
                var key = game.Key;
                var status = game.SaveStatus;
                var capacity = active is null ? null : await ReadCapacityAsync(game, token).ConfigureAwait(false);
                rows.Add(new LocalGame(game.Id, key.WorldId, key.ServerName, key.Host, key.Port, key.Transport,
                    capacity?.ActivePlayers ?? active?.Services.Get<ConnectionManager>().ConnectedPlayerCount ?? 0,
                    game.Config.Server.MaxPlayers, active is null,
                    status.SavedAt, status.Error, game.Runtime.Elapsed, active?.LifecycleState ?? GameHostLifecycleState.Stopped)
                {
                    Publication = active is null ? GamePublicationStatus.CleanupPending : game.Publication,
                    Capacity = capacity
                });
            }
            return rows;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc/>
    public GameCreationOptions GetCreationOptions()
    {
        var config = ServerConfiguration.Load(_serverConfigPath);
        string path = GetWorldPath(GetMatchSettings(config));
        var worlds = Directory.EnumerateFiles(Path.GetDirectoryName(path)!, "*.json")
            .Select(file => Path.GetFileName(file)).Order(StringComparer.OrdinalIgnoreCase).ToArray();
        return new(worlds, Path.GetFileName(path), config.Server.MaxPlayers);
    }

    /// <inheritdoc/>
    public Task<Guid> CreateAsync(string serverName, int snapshotIntervalSeconds = 60, CancellationToken token = default)
    {
        var options = GetCreationOptions();
        return CreateAsync(new GameCreationSettings(serverName, options.DefaultWorld, options.MaxPlayers, snapshotIntervalSeconds), token);
    }

    /// <inheritdoc/>
    public async Task<Guid> CreateAsync(GameCreationSettings settings, CancellationToken token = default)
    {
        var (serverName, world, maxPlayers, snapshotIntervalSeconds) = settings;
        ArgumentException.ThrowIfNullOrWhiteSpace(serverName);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(snapshotIntervalSeconds);
        await _gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_closed, this);
            var session = RequireSession();
            var config = ServerConfiguration.Load(_serverConfigPath);
            if (maxPlayers < 1 || maxPlayers > config.Server.MaxConcurrentConnections)
            {
                throw new InvalidDataException($"Choose between 1 and {config.Server.MaxConcurrentConnections} players.");
            }
            var match = GetMatchSettings(config);
            string folder = Path.GetDirectoryName(GetWorldPath(match))!;
            if (string.IsNullOrWhiteSpace(world) || Path.GetFileName(world) != world ||
                !world.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("Select an installed world.");
            }
            match.WorldStatePath = Path.Combine(folder, world);
            var state = await ClanIronSim.WorldState.WorldState.LoadAsync(match.WorldStatePath, token).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(state.Id) || state.Map?.Regions is not { Count: > 0 })
            {
                throw new InvalidDataException("The selected world requires an ID and at least one region.");
            }
            config.ModuleOptions["clan_iron"] = JsonSerializer.SerializeToElement(match);
            config = config with { Server = config.Server with { MaxPlayers = maxPlayers } };
            var id = Guid.NewGuid();
            var directory = Directory.CreateDirectory(GameDirectory(session.OwnerId, id));
            var lease = OpenLease(directory.FullName);
            try
            {
                await StartGameAsync(id, serverName.Trim(), snapshotIntervalSeconds, session, config, token,
                    initialWorld: state).ConfigureAwait(false);
                _games[id].Lease = lease;
            }
            catch
            {
                lease.Dispose();
                throw;
            }
            return id;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc/>
    public async Task ShutdownAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            _closed = true;
            var failures = new List<Exception>();
            foreach (var game in _games.Values.ToArray())
            {
                try
                {
                    await CloseGameAsync(game).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    failures.Add(ex);
                }
            }
            if (failures.Count > 0)
            {
                throw new AggregateException(failures);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private static ClanIronSimMatchSettings GetMatchSettings(GameHostConfig config)
    {
        if (config.ModuleOptions.TryGetValue("clan_iron", out var options))
        {
            return options.Deserialize<ClanIronSimMatchSettings>(new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                ?? throw new InvalidDataException("The ClanIron match settings are invalid.");
        }
        return new ClanIronSimMatchSettings();
    }

    private static string GetWorldPath(ClanIronSimMatchSettings settings) =>
        Path.GetFullPath(settings.WorldStatePath, AppContext.BaseDirectory);

    private IHostedGameSession RequireSession()
    {
        return _getSession() is IHostedGameSession session && session.OwnerId != Guid.Empty
            ? session : throw new OperatorSignInRequiredException();
    }

    private async Task StartGameAsync(Guid id, string serverName, int snapshotIntervalSeconds,
        IHostedGameSession session, GameHostConfig config, CancellationToken token, HostedGameSnapshot? restored = null,
        ClanIronSim.WorldState.WorldState? initialWorld = null, bool preservePrevious = false)
    {
        string directory = Path.Combine(_runtimeDirectory, session.OwnerId.ToString("N"), id.ToString("N"));
        if (!ServerConfiguration.TryResolveBindAddress(config.Server.Host, out var address))
        {
            throw new InvalidDataException("The game profile contains an invalid bind address.");
        }
        int port = config.Server.Port;
        if (!_useProfileNetwork)
        {
            using var socket = config.Networking.Protocol == TransportProtocol.Udp
                ? new Socket(address!.AddressFamily, SocketType.Dgram, ProtocolType.Udp)
                : new Socket(address!.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
            socket.Bind(new IPEndPoint(address, 0));
            port = ((IPEndPoint)socket.LocalEndPoint!).Port;
        }
        config = config with
        {
            GameMode = config.GameMode with { InitialStateId = "match" },
            Server = config.Server with { Port = port, DataPath = Path.Combine(directory, "Data") }
        };
        var launcher = new ServerLauncher(Path.Combine(directory, "game-server.json"),
            builder =>
            {
                if (session is IGameTicketSession tickets)
                {
                    builder.AddService(new GameAccountBindings((ticket, cancellation) =>
                    {
                        var verifier = _getSession() is IHostedGameSession current && current.OwnerId == session.OwnerId
                            && current is IGameTicketSession active ? active : tickets;
                        return verifier.ConsumeGameTicketAsync(id, ticket, cancellation);
                    }, restored?.Accounts));
                }
                else if (restored?.Accounts is not null)
                {
                    throw new InvalidOperationException("This game requires an account verification provider.");
                }
                if (restored is not null)
                {
                    builder.AddService(ClanIronSim.GameOverlord.RestoreSnapshot(restored.SimulationJson));
                    builder.AddService(restored.Phase);
                }
                else if (initialWorld is not null)
                {
                    builder.AddService(new ClanIronSim.GameOverlord(initialWorld));
                }
                builder.AddModule(new ClanIronSimMatchModule());
            });
        HostedGame? game = null;
        try
        {
            await Task.Run(() => launcher.StartAsync(config, token), token).ConfigureAwait(false);
            var host = launcher.ActiveHost!;
            var world = ((host.ActiveGameState as MatchState)?.Match as ClanIronSimMatch)?.Overlord?.World
                ?? throw new InvalidOperationException("The game did not load a world.");
            var endpoint = host.Services.Get<ConnectionManager>().ListenEndPoint
                ?? throw new InvalidOperationException("The game did not open an endpoint.");
            string hostName = ServerConfiguration.ResolveAdvertisedHost(config.Server, endpoint.Address);
            var key = new GameInstanceKey(world.Id, serverName, hostName, endpoint.Port, config.Networking.Protocol.ToString().ToLowerInvariant());
            game = new HostedGame(id, session, launcher, key, snapshotIntervalSeconds, config);
            ObserveNaturalCompletion(game);
            // A restored game already has a durable checkpoint. Do not rotate it on failed registration.
            if (restored is null)
            {
                await SaveSnapshotAsync(game, token).ConfigureAwait(false);
            }
            var result = await session.RegisterAsync(id, key, config.Server.MaxPlayers, token).ConfigureAwait(false);
            EnsureSuccess(result);
            if (restored is not null)
            {
                await SaveSnapshotAsync(game, token, preservePrevious).ConfigureAwait(false);
            }
            game.Publisher = Task.WhenAll(PublishHeartbeatsAsync(game), SavePeriodicallyAsync(game), TrackRegistrationsAsync(game));
            _games.Add(id, game);
            UpdateRunningCount();
        }
        catch
        {
            try
            {
                await launcher.StopAsync().ConfigureAwait(false);
            }
            finally
            {
                if (game is not null)
                {
                    game.CompletionSubscription?.Dispose();
                    game.Lifetime.Dispose();
                    if (restored is null)
                    {
                        MarkEnded(session.OwnerId, id);
                    }
                    var result = await session.UnregisterAsync(id, game.Key, CancellationToken.None).ConfigureAwait(false);
                    if (!result.Success)
                    {
                        Trace.TraceWarning("Launch rollback for {0}: {1}", id, result.ErrorMessage);
                    }
                }
            }
            throw;
        }
    }

    private async Task CloseGameAsync(HostedGame game)
    {
        game.Lifetime.Cancel();
        await game.Publisher.ConfigureAwait(false);
        Exception? saveFailure = null;
        if (game.Launcher.ActiveHost is not null && !IsEnded(game.OwnerId, game.Id))
        {
            try
            {
                await game.Host.UpdateLoop.StopUpdateLoopAsync().ConfigureAwait(false);
                if (!IsEnded(game.OwnerId, game.Id))
                {
                    await WriteSnapshotAsync(CaptureSnapshot(game), CancellationToken.None).ConfigureAwait(false);
                }
            }
            catch (Exception ex)
            {
                saveFailure = ex;
            }
        }
        await game.Launcher.StopAsync().ConfigureAwait(false);
        game.Runtime.Stop();
        game.CompletionSubscription?.Dispose();
        UpdateRunningCount();
        var session = _getSession() is IHostedGameSession current && current.OwnerId == game.OwnerId ? current : game.Session;
        EnsureSuccess(await session.UnregisterAsync(game.Id, game.Key, CancellationToken.None).ConfigureAwait(false));
        game.Lease?.Dispose();
        _games.Remove(game.Id);
        game.Lifetime.Dispose();
        if (saveFailure is not null)
        {
            throw new IOException("The final snapshot could not be saved.", saveFailure);
        }
    }

    private static Task<ResponseStatus> PublishCapacityAsync(IHostedGameSession session, HostedGame game, ConnectionManager connections, CancellationToken token)
    {
        if (session is IGameCapacitySession capacity)
        {
            var accounts = connections.CaptureOccupiedAccounts(out int connected);
            return capacity.PublishCapacityAsync(game.Id, game.Key, connected, accounts, token);
        }
        return session.HeartbeatAsync(game.Id, game.Key, connections.SessionCount, token);
    }

    private void UpdateRunningCount()
    {
        _runningCount = _games.Values.Count(game => game.Launcher.ActiveHost is not null);
    }

    private async Task PublishHeartbeatsAsync(HostedGame game)
    {
        var connections = game.Host.Services.Get<ConnectionManager>();
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(game.Config.Server.DirectoryHeartbeatSeconds));
        var token = game.Lifetime.Token;
        try
        {
            while (await timer.WaitForNextTickAsync(token).ConfigureAwait(false))
            {
                try
                {
                    var session = _getSession() is IHostedGameSession current && current.OwnerId == game.OwnerId
                        ? current : game.Session;
                    var result = await PublishCapacityAsync(session, game, connections, token).ConfigureAwait(false);
                    if (!result.Success && game.Publication is GamePublicationStatus.Failed or GamePublicationStatus.AuthenticationRequired)
                    {
                        // An expired row normally revives on heartbeat. Restore only a missing registration.
                        var rows = await session.ListRunningInstancesAsync(token).ConfigureAwait(false);
                        if (!rows.Any(row => row.Id == game.Id))
                        {
                            EnsureSuccess(await session.RegisterAsync(game.Id, game.Key, game.Config.Server.MaxPlayers, token).ConfigureAwait(false));
                            result = await PublishCapacityAsync(session, game, connections, token).ConfigureAwait(false);
                        }
                    }
                    EnsureSuccess(result);
                    game.Publication = GamePublicationStatus.Published;
                    if (game.Registered < 0)
                    {
                        game.RequestRegistrationSync();
                    }
                }
                catch (OperatorSignInRequiredException)
                {
                    game.Publication = GamePublicationStatus.AuthenticationRequired;
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex)
                {
                    game.Publication = game.Publication == GamePublicationStatus.Published
                        ? GamePublicationStatus.Delayed : GamePublicationStatus.Failed;
                    Trace.TraceWarning("Could not refresh game {0}: {1}", game.Id, ex.Message);
                }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
    }

    private static void EnsureSuccess(ResponseStatus result)
    {
        if (!result.Success)
        {
            throw new InvalidOperationException(result.ErrorMessage);
        }
    }

    private sealed partial class HostedGame(Guid id, IHostedGameSession session, ServerLauncher launcher,
        GameInstanceKey key, int snapshotIntervalSeconds, GameHostConfig config)
    {
        internal volatile GamePublicationStatus Publication = GamePublicationStatus.Published;

        internal FileStream? Lease { get; set; }
        internal Stopwatch Runtime { get; } = Stopwatch.StartNew();
        internal GameHostConfig Config { get; } = config;
        internal Guid Id { get; } = id;
        internal Guid OwnerId => Session.OwnerId;
        internal string ServerName => Key.ServerName;
        internal IHostedGameSession Session { get; } = session;
        internal ServerLauncher Launcher { get; } = launcher;
        internal GameHost Host { get; } = launcher.ActiveHost!;
        internal GameInstanceKey Key { get; } = key;
        internal int SnapshotIntervalSeconds { get; } = snapshotIntervalSeconds;
        internal CancellationTokenSource Lifetime { get; } = new();
        internal Task Publisher { get; set; } = Task.CompletedTask;
    }
}
