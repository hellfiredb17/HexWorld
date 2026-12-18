using System.Text;
using ClanIronSim.Commands;
using ClanIronSim.Entity;
using ClanIronSim.Player;
using HawkNet.Core.Server;
using HawkNet.Core.Shared;
using SimWorldState = ClanIronSim.WorldState.WorldState;

namespace ClanIronSim.HawkNet;

public sealed class ClanIronSimMatch : GameMatchBase
{
    private readonly ClanIronSimMatchSettings _settings;
    private readonly List<MatchPlayer> _waiting = new();
    private readonly HashSet<int> _admitted = new();
    private GameOverlord? _overlord;

    public GameOverlord? Overlord => _overlord;

    /// <summary>Creates a match using the simulation settings.</summary>
    public ClanIronSimMatch()
        : this(new ClanIronSimMatchSettings())
    {
    }

    /// <summary>Creates a match using the simulation settings.</summary>
    public ClanIronSimMatch(ClanIronSimMatchSettings settings)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
    }

    /// <summary>Reports the current player admission state on the match update loop.</summary>
    public int GetAdmission(int id)
    {
        if (_admitted.Contains(id))
        {
            return 0;
        }
        int index = _waiting.FindIndex(entry => entry.PlayerId == id);
        return index < 0 ? -1 : index + 1;
    }

    /// <summary>Reads spawn capacity and player assignments on the match update loop.</summary>
    public (int TotalSpawns, int OpenSpawns, int OpenNearby, int[] Waiting, int[] Assigned) GetCapacity()
    {
        var slots = _overlord!.FindSpawns(_settings.SpawnSearchRadius);
        return (slots.Total, slots.Available, slots.Open.Count - slots.Available,
            _waiting.Select(player => player.PlayerId).ToArray(),
            _overlord.Players.Profiles.Select(profile => profile.Id).Where(HasCharacter).ToArray());
    }

    /// <summary>Loads the configured simulation world and spawns the connected players.</summary>
    public override async Task InitializeAsync(IGameMatchContext context, MatchPayload payload, CancellationToken token = default)
    {
        await base.InitializeAsync(context, payload, token).ConfigureAwait(false);
        string worldStatePath = ResolveWorldStatePath(_settings.WorldStatePath);
        Context.Logger.Log(
            $"Initializing ClanIron match worldStatePath='{worldStatePath}' connectedPlayers={Players.Count(player => player.IsConnected)}.",
            nameof(ClanIronSimMatch));
        _overlord = context.Services.TryGet<GameOverlord>(out var restored) ? restored : new GameOverlord(await SimWorldState.LoadAsync(worldStatePath, token).ConfigureAwait(false));
        if (_settings.SpawnSearchRadius < 0)
        {
            throw new InvalidDataException("SpawnSearchRadius cannot be negative.");
        }
        foreach (MatchPlayer player in Players.Where(player => player.IsConnected))
        {
            AddSimPlayer(player);
        }
    }

    /// <summary>Subscribes the match to game state messages and base match events.</summary>
    public override async Task SubscribeAsync(CancellationToken token = default)
    {
        await base.SubscribeAsync(token).ConfigureAwait(false);
        Subscribe<GameStateMessageReceivedEvent>(OnGameStateMessageReceived);
    }

    /// <summary>Advances the simulation and publishes resulting actions to the match.</summary>
    public override async Task UpdateAsync(float deltaTime, CancellationToken token = default)
    {
        if (_overlord is null)
        {
            return;
        }

        if (_waiting.Count > 0)
        {
            AdmitWaitingPlayers();
        }
        IReadOnlyList<SimAction> actions = await _overlord.UpdateAsync(deltaTime, token).ConfigureAwait(false);
        foreach (SimAction action in actions)
        {
            await SendSimActionAsync(action, token).ConfigureAwait(false);
        }
    }

    protected override async Task OnPlayerJoinedAsync(MatchPlayer player, CancellationToken token)
    {
        await base.OnPlayerJoinedAsync(player, token).ConfigureAwait(false);
        AddSimPlayer(player);
    }

    protected override async Task OnPlayerDisconnectedAsync(MatchPlayer player, ConnectionCloseReason reason, CancellationToken token)
    {
        await base.OnPlayerDisconnectedAsync(player, reason, token).ConfigureAwait(false);
        _waiting.RemoveAll(entry => entry.PlayerId == player.PlayerId);
        _admitted.Remove(player.PlayerId);
        if (reason == ConnectionCloseReason.SessionTimeout && !Context.Services.TryGet<GameAccountBindings>(out _))
        {
            _overlord?.TryRemovePlayer(player.PlayerId);
        }
    }

    private async Task OnGameStateMessageReceived(GameStateMessageReceivedEvent gameEvent, CancellationToken token)
    {
        if (_overlord is null || !IsClanIronMessage(gameEvent.MessageId))
        {
            return;
        }

        if (gameEvent.MessageId == ClanIronSimHawkNetMessageIds.Admission)
        {
            int status = GetAdmission(gameEvent.PlayerId);
            await SendGameStateMessageToPlayerAsync(gameEvent.PlayerId, gameEvent.MessageId,
                Encoding.UTF8.GetBytes(status.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                DeliveryOptions.ReliableGameplay, token).ConfigureAwait(false);
            return;
        }
        if (!_admitted.Contains(gameEvent.PlayerId))
        {
            return;
        }
        Context.Logger.Log(
            $"ClanIron game-state message received player={gameEvent.PlayerId} messageId='{gameEvent.MessageId}' payloadBytes={gameEvent.Payload.Length}.",
            nameof(ClanIronSimMatch));
        switch (gameEvent.MessageId)
        {
            case ClanIronSimHawkNetMessageIds.SimCommand:
                HandleSimCommand(gameEvent.PlayerId, gameEvent.Payload);
                break;
            case ClanIronSimHawkNetMessageIds.SimRequest:
                await HandleSimRequestAsync(gameEvent.PlayerId, gameEvent.Payload, token).ConfigureAwait(false);
                break;
            default:
                break;
        }
    }

    private void HandleSimCommand(int playerId, byte[] payload)
    {
        if (_overlord is null)
        {
            return;
        }

        SimCommand command = SimJson.FromJson<SimCommand>(Encoding.UTF8.GetString(payload));
        Context.Logger.Log(
            $"ClanIron sim command player={playerId} type={command.Type} payloadBytes={payload.Length}.",
            nameof(ClanIronSimMatch));
        if (command.PlayerMoveToWorldPosition is not null)
        {
            command.PlayerMoveToWorldPosition.PlayerId = playerId;
        }

        _overlord.EnqueueCommand(command);
        Context.Logger.Log($"ClanIron sim command queued player={playerId} type={command.Type}.", nameof(ClanIronSimMatch));
    }

    private async Task HandleSimRequestAsync(int playerId, byte[] payload, CancellationToken token)
    {
        if (_overlord is null)
        {
            return;
        }

        SimRequest request = SimJson.FromJson<SimRequest>(Encoding.UTF8.GetString(payload));
        Context.Logger.Log(
            $"ClanIron sim request player={playerId} type={request.Type} payloadBytes={payload.Length}.",
            nameof(ClanIronSimMatch));
        SimResponse response = await _overlord.RunRequestAsync(request, token).ConfigureAwait(false);
        byte[] responsePayload = Encoding.UTF8.GetBytes(SimJson.ToJson(response));
        Context.Logger.Log(
            $"ClanIron sim response player={playerId} type={response.Type} payloadBytes={responsePayload.Length}.",
            nameof(ClanIronSimMatch));
        await SendGameStateMessageToPlayerAsync(
            playerId,
            ClanIronSimHawkNetMessageIds.SimResponse,
            responsePayload,
            DeliveryOptions.ReliableGameplay,
            token).ConfigureAwait(false);
    }

    private bool HasCharacter(int id)
    {
        return _overlord!.TryGetPlayerNavigator(id, out var navigator) && navigator is not null
            && _overlord.Players.TryGetPlayerIdForNavigator(navigator.Id, out int assigned) && assigned == id;
    }

    private void AddSimPlayer(MatchPlayer player)
    {
        int id = player.PlayerId;
        if (_overlord!.Players.TryGetProfile(id, out _))
        {
            if (HasCharacter(id))
            {
                _admitted.Add(id);
            }
            else
            {
                Context.Logger.Warning($"Missing navigator for player {id}.", nameof(ClanIronSimMatch));
            }
            return;
        }
        if (!_waiting.Any(entry => entry.PlayerId == id))
        {
            _waiting.Add(player);
        }
        AdmitWaitingPlayers();
    }

    private void AdmitWaitingPlayers()
    {
        while (_waiting.Count > 0)
        {
            var next = _waiting[0];
            var profile = new PlayerProfile { Id = next.PlayerId, DisplayName = next.DisplayName };
            if (!_overlord!.TryAddPlayer(profile, _settings.SpawnSearchRadius, out var navigator, out bool waiting))
            {
                if (waiting)
                {
                    return;
                }
                _waiting.RemoveAt(0);
                Context.Logger.Warning($"Character creation failed for player {next.PlayerId}.", nameof(ClanIronSimMatch));
                continue;
            }
            _waiting.RemoveAt(0);
            if (navigator is null || !_overlord.TryGetPlayerNavigator(next.PlayerId, out var assigned) || assigned != navigator)
            {
                Context.Logger.Warning($"Navigator assignment failed for player {next.PlayerId}.", nameof(ClanIronSimMatch));
                continue;
            }
            _admitted.Add(next.PlayerId);
        }
    }

    private async Task SendSimActionAsync(SimAction action, CancellationToken token)
    {
        byte[] payload = Encoding.UTF8.GetBytes(SimJson.ToJson(action));
        DeliveryOptions delivery = action.Type == SimActionType.Move && action.Move?.Status == MoveStatus.Continuing
            ? DeliveryOptions.UnreliableGameplay
            : DeliveryOptions.ReliableGameplay;
        if (action.Target == SimActionTarget.Player && action.PlayerId is int playerId)
        {
            Context.Logger.Log(
                $"ClanIron sim action to player={playerId} type={action.Type} payloadBytes={payload.Length}.",
                nameof(ClanIronSimMatch));
            await SendGameStateMessageToPlayerAsync(
                playerId,
                ClanIronSimHawkNetMessageIds.SimAction,
                payload,
                delivery,
                token).ConfigureAwait(false);
            return;
        }

        Context.Logger.Log(
            $"ClanIron sim action broadcast type={action.Type} payloadBytes={payload.Length}.",
            nameof(ClanIronSimMatch));
        await BroadcastGameStateMessageAsync(
            ClanIronSimHawkNetMessageIds.SimAction,
            payload,
            delivery,
            token).ConfigureAwait(false);
    }

    private Task SendGameStateMessageToPlayerAsync(
        int playerId,
        string messageId,
        byte[] payload,
        DeliveryOptions delivery,
        CancellationToken token)
    {
        return Context.Events.DispatchAsync(
            new SendPlayerMessageEvent(
                playerId,
                PacketType.GameStateMessage,
                GameStateMessageProtocol.Encode(new GameStateMessage
                {
                    MessageId = messageId,
                    Payload = payload
                }, Context.PayloadCodec),
                delivery),
            token);
    }

    private Task BroadcastGameStateMessageAsync(string messageId, byte[] payload, DeliveryOptions delivery, CancellationToken token)
    {
        return Context.Events.DispatchAsync(
            new BroadcastMessageEvent(
                PacketType.GameStateMessage,
                GameStateMessageProtocol.Encode(new GameStateMessage
                {
                    MessageId = messageId,
                    Payload = payload
                }, Context.PayloadCodec),
                delivery),
            token);
    }

    private static bool IsClanIronMessage(string messageId)
    {
        return messageId.StartsWith("clan_iron.", StringComparison.OrdinalIgnoreCase);
    }

    private static string ResolveWorldStatePath(string path)
    {
        if (Path.IsPathRooted(path))
        {
            return path;
        }

        return Path.Combine(AppContext.BaseDirectory, path);
    }
}
