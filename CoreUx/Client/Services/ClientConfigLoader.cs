using System.Text.Json;
using System.Text.Json.Serialization;
using HawkNet.Core.Client;

namespace HawkNet.CoreUx.Client.Services;

public static class ClientConfigLoader
{
    private static readonly JsonSerializerOptions _jsonOptions = CreateJsonOptions();

    /// <summary>Reads the configuration file or supplies defaults when no file is available.</summary>
    public static GameClientConfig LoadOrDefault(string? path = null)
    {
        string? resolvedPath = path ?? FindDefaultConfigPath();
        if (resolvedPath is null || !File.Exists(resolvedPath))
        {
            return new GameClientConfig();
        }

        try
        {
            string json = File.ReadAllText(resolvedPath);
            return JsonSerializer.Deserialize<GameClientConfig>(json, _jsonOptions) ?? new GameClientConfig();
        }
        catch
        {
            return new GameClientConfig();
        }
    }

    /// <summary>Writes the client configuration to the specified path.</summary>
    public static async Task SaveAsync(GameClientConfig config, string path, CancellationToken token = default)
    {
        string? directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        string json = JsonSerializer.Serialize(config, _jsonOptions);
        await File.WriteAllTextAsync(path, json, token);
    }

    /// <summary>Searches for the default configuration file relative to the application directory.</summary>
    public static string? FindDefaultConfigPath()
    {
        string baseDirectory = AppContext.BaseDirectory;
        var directory = new DirectoryInfo(baseDirectory);
        while (directory is not null)
        {
            string localConfig = Path.Combine(directory.FullName, "Config", "game-client.json");
            if (File.Exists(localConfig))
            {
                return localConfig;
            }

            string repositoryConfig = Path.Combine(directory.FullName, "HawkNet", "Config", "game-client.json");
            if (File.Exists(repositoryConfig))
            {
                return repositoryConfig;
            }

            directory = directory.Parent;
        }

        return null;
    }

	private static JsonSerializerOptions CreateJsonOptions()
	{
		var options = new JsonSerializerOptions
		{
			PropertyNameCaseInsensitive = true,
			ReadCommentHandling = JsonCommentHandling.Skip,
			AllowTrailingCommas = true,
			WriteIndented = true
		};
		options.Converters.Add(new JsonStringEnumConverter());
		return options;
	}
}
