namespace HawkNet.Core.Server;

/// <summary>Maps verified account identities to stable player slots for one hosted game.</summary>
public sealed class GameAccountBindings
{
    private readonly Func<Guid, CancellationToken, Task<Guid?>> _consume;
    private readonly Dictionary<Guid, int> _players;

    /// <summary>Creates a game-scoped verifier with the player's previously saved assignments.</summary>
    public GameAccountBindings(Func<Guid, CancellationToken, Task<Guid?>> consume, Dictionary<Guid, int>? players)
    {
        _consume = consume;
        _players = players is null ? new() : new(players);
        if (_players.ContainsKey(Guid.Empty) || _players.Values.Any(id => id <= 0)
            || _players.Values.Distinct().Count() != _players.Count)
        {
            throw new InvalidDataException("Invalid saved player assignments.");
        }
    }

    internal Task<Guid?> ConsumeAsync(Guid ticket, CancellationToken token) => _consume(ticket, token);

    internal bool TryGetPlayer(Guid account, out int id) => _players.TryGetValue(account, out id);

    internal void Assign(Guid account, int id) => _players.Add(account, id);

    internal Dictionary<Guid, int> Copy() => new(_players);
}
