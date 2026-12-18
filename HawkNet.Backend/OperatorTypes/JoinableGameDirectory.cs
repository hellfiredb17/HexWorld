using System.Net.Http.Json;

namespace HawkNet.Backend.Supabase;

public sealed partial class OperatorUrlAndKeyBackend : IJoinableGameDirectory
{
    /// <summary>Reads the public game endpoints in stable instance ID order.</summary>
    public async Task<IReadOnlyList<JoinableGame>> ListJoinableGamesAsync(CancellationToken token)
    {
        return await ReadGamesAsync(async path =>
        {
            using var request = Request(HttpMethod.Get, path);
            return await _http.SendAsync(request, token).ConfigureAwait(false);
        }, token).ConfigureAwait(false);
    }

    private static async Task<IReadOnlyList<JoinableGame>> ReadGamesAsync(Func<string, Task<HttpResponseMessage>> send, CancellationToken token)
    {
        var games = new List<JoinableGame>();
        while (true)
        {
            string after = games.Count == 0 ? "" : $"&id=gt.{games[^1].Id:D}";
            using var response = await send("rest/v1/rpc/list_joinable_games?order=id&limit=100" + after).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            var page = await response.Content.ReadFromJsonAsync<JoinableGame[]>(_json, token).ConfigureAwait(false)
                ?? throw new InvalidDataException("The game directory returned an invalid response.");
            if (page.Length == 0)
            {
                return games;
            }
            games.AddRange(page);
        }
    }
}
