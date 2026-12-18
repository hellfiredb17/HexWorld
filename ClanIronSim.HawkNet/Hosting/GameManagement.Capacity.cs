using System.Diagnostics;
using System.Threading.Channels;
using HawkNet.Backend;
using HawkNet.Core.Server;
using HawkNet.Game.GameState.Match;

namespace ClanIronSim.HawkNet.Hosting;

public partial class GameManagement
{
    private static async Task<GameCapacity?> ReadCapacityAsync(HostedGame game, CancellationToken token)
    {
        var host = game.Host;
        GameCapacity? result = null;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(2));
        try
        {
            await host.ExecutionScheduler.ScheduleAsync(_ =>
            {
                if (host.ActiveGameState is MatchState { Match: ClanIronSimMatch match })
                {
                    var (total, open, nearby, waiting, assigned) = match.GetCapacity();
                    var connections = host.Services.Get<ConnectionManager>();
                    var connected = connections.CaptureConnectedPlayers(out int reserved);
                    var settings = game.Config.Server;
                    int registered = game.Registered;
                    result = new GameCapacity(connections.ActiveConnections, settings.MaxConcurrentConnections,
                        connected.Intersect(assigned).Count(), settings.MaxPlayers, reserved, connected.Intersect(waiting).Count(),
                        registered < 0 ? null : registered, total, open, nearby);
                }
                return Task.CompletedTask;
            }, deadline.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            // A stalled simulation must not prevent local management during an outage.
        }
        catch (InvalidOperationException ex)
        {
            Trace.TraceWarning("Could not read capacity for {0}: {1}", game.Id, ex.Message);
        }
        return result;
    }

    private async Task TrackRegistrationsAsync(HostedGame game)
    {
        if (game.Session is not IGameRegistrationSession)
        {
            return;
        }
        var connections = game.Host.Services.Get<ConnectionManager>();
        var token = game.Lifetime.Token;
        connections.PlayerConnected += game.RequestRegistrationSync;
        game.RequestRegistrationSync();
        async Task SyncAsync(CancellationToken cancellation)
        {
            try
            {
                var session = _getSession() is IHostedGameSession current && current.OwnerId == game.OwnerId
                    ? current : game.Session;
                var players = connections.CaptureAccounts(out _)?.Keys.ToArray() ?? [];
                game.Registered = await ((IGameRegistrationSession)session).RegisterPlayersAsync(game.Id, players, cancellation).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                game.Registered = -1;
                Trace.TraceWarning("Registration count unavailable for {0}: {1}", game.Id, ex.Message);
            }
        }
        try
        {
            await foreach (var signal in game.RegistrationRequests.Reader.ReadAllAsync(token).ConfigureAwait(false))
            {
                await SyncAsync(token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Flush pending verified joins before removing the live directory row.
        }
        finally
        {
            connections.PlayerConnected -= game.RequestRegistrationSync;
            using var final = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await SyncAsync(final.Token).ConfigureAwait(false);
        }
    }

    private sealed partial class HostedGame
    {
        internal volatile int Registered = -1;
        internal Channel<bool> RegistrationRequests { get; } = Channel.CreateBounded<bool>(1);

        internal void RequestRegistrationSync(int playerId = 0)
        {
            RegistrationRequests.Writer.TryWrite(true);
        }
    }
}
