using System.Text.Json;
using HawkNet.Backend;
using HawkNet.Backend.Supabase;

namespace HawkNet.Desktop.Services;

internal static class OperatorBackendFactory
{
    private static readonly HttpClient _http = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(15)
    };

    internal static IOperatorBackend CreateBackend()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Config", "backend.json");
        using var config = JsonDocument.Parse(File.ReadAllText(path));
        JsonElement root = config.RootElement;
        return root.GetProperty("provider").GetString() switch
        {
            "Supabase" => new SupabaseOperatorBackend(_http,
                new Uri(root.GetProperty("projectUrl").GetString() ?? ""),
                root.GetProperty("publishableKey").GetString() ?? ""),
            _ => throw new InvalidOperationException("Unknown backend provider in Config/backend.json.")
        };
    }
}
