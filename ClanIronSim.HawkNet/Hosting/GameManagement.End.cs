using System.Diagnostics;
using HawkNet.Core;
using HawkNet.Core.Server;
using HawkNet.Game.GameState.Match;

namespace ClanIronSim.HawkNet.Hosting;

public partial class GameManagement
{
    /// <summary>Permanently ends the selected game after verifying ownership and reports cleanup failures to the caller.</summary>
    public async Task EndAsync(Guid instanceId, CancellationToken token = default)
    {
        await _gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_closed, this);
            var session = RequireSession();
            if (!_games.TryGetValue(instanceId, out var game) || game.OwnerId != session.OwnerId)
            {
                throw new InvalidOperationException("The selected game is unavailable for this operator.");
            }
            MarkEnded(game.OwnerId, game.Id);
            await CloseGameAsync(game).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private void ObserveNaturalCompletion(HostedGame game)
    {
        void OnCompleted()
        {
            MarkEnded(game.OwnerId, game.Id);
            // Stopping the host waits for its update loop, which may be dispatching this event.
            _ = Task.Run(() => CloseCompletedGameAsync(game));
        }

        game.CompletionSubscription = game.Host.Services.Get<IEventDispatcher>()
            .Subscribe<MatchCompletedEvent>((_, _) =>
            {
                OnCompleted();
                return Task.CompletedTask;
            });
        if (game.Host.ActiveGameState is MatchState { IsComplete: true })
        {
            OnCompleted();
        }
    }

    private async Task CloseCompletedGameAsync(HostedGame game)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_games.TryGetValue(game.Id, out var current) && ReferenceEquals(current, game))
            {
                await CloseGameAsync(game).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            Trace.TraceError("Could not close completed game {0}: {1}", game.Id, ex.Message);
        }
        finally
        {
            _gate.Release();
        }
    }

    private sealed partial class HostedGame
    {
        internal IDisposable? CompletionSubscription { get; set; }
    }
}
