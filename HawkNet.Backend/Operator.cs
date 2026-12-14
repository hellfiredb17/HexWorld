using System.Text.Json;
using HawkNet.Backend.Supabase;

namespace HawkNet.Backend;

/// <summary>Configures the connection to the operator backend.</summary>
public sealed record OperatorConfig
{
    public bool AllowAutoRedirect { get; init; }
    public int TimeoutRequestInSec { get; init; } = 15;

    /// <summary>Gets the backend config path relative to the operator config directory.</summary>
    public string? OperatorBackendPath { get; init; }
}

/// <summary>Configures and creates operator backends.</summary>
public interface IOperator
{
    bool IsReady { get; }

    /// <summary>Loads or creates the operator settings. Success can also indicate that backend setup is needed.</summary>
    Task<ResponseStatus> ConfigureFromFileAsync(string filePath, CancellationToken token = default);

    /// <summary>Creates a backend with independent sign-in state using the loaded configuration.</summary>
    IOperatorBackend CreateBackend();

    /// <summary>Creates the selected provider's account adapter if installed.</summary>
    IAccountProvider CreateAccountProvider();
}

/// <summary>Loads and saves operator settings and creates configured backends.</summary>
public sealed class Operator : IOperator, IDisposable
{
    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private readonly Dictionary<string, IOperatorBackendHandler> _handlers;
    private readonly Dictionary<(bool AllowAutoRedirect, int Timeout), HttpClient> _clients = new();
    private readonly SemaphoreSlim _configGate = new(1);
    private Func<IOperatorBackend>? _createBackend;
    private bool _disposed;

    public bool IsReady => _createBackend is not null;

    public JsonElement? BackendConfig { get; private set; }

    public string? ConfiguredProviderId => BackendConfig is { } config ? ResolveHandler(config).ProviderId : null;

    public IReadOnlyCollection<IOperatorBackendHandler> BackendHandlers => _handlers.Values;

    /// <summary>Creates an operator with the built-in backend handlers.</summary>
    public Operator() : this([new UrlAndKeyBackendHandler()])
    {
    }

    /// <summary>Registers installed handlers by their stable provider IDs.</summary>
    public Operator(IEnumerable<IOperatorBackendHandler> handlers)
    {
        _handlers = handlers.ToDictionary(handler => handler.ProviderId, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Loads or creates the operator settings. Success can also indicate that backend setup is needed.</summary>
    public Task<ResponseStatus> ConfigureFromFileAsync(string filePath, CancellationToken token = default)
    {
        return UpdateConfigurationAsync(async () =>
        {
            string configPath = Path.GetFullPath(filePath);
            OperatorConfig config = await LoadOrCreateConfigAsync(configPath, token).ConfigureAwait(false);
            string? backendPath = ResolveBackendPath(configPath, config.OperatorBackendPath);
            if (backendPath is null)
            {
                SetBackend(null, null);
                return;
            }

            JsonElement backendConfig;
            try
            {
                backendConfig = await ReadJsonAsync<JsonElement>(backendPath, token).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
            {
                SetBackend(null, null);
                return;
            }

            SetBackend(backendConfig, PrepareBackend(config, backendConfig));
        }, token);
    }

    /// <summary>Saves a validated backend config and updates the operator config to reference it.</summary>
    public Task<ResponseStatus> SaveBackendAsync(string filePath, SignInType signInType, string provider,
        IReadOnlyDictionary<string, string> values, CancellationToken token = default)
    {
        return SaveConfigurationAsync(filePath, () => GetLegacyHandler(signInType), provider, values, token);
    }

    /// <summary>Saves the selected installed provider independently of its user-facing name.</summary>
    public Task<ResponseStatus> SaveBackendAsync(string filePath, string providerId, string provider,
        IReadOnlyDictionary<string, string> values, CancellationToken token = default)
    {
        return SaveConfigurationAsync(filePath, () => GetHandler(providerId), provider, values, token);
    }

    /// <summary>Removes the saved backend config and clears its path while preserving other settings.</summary>
    public Task<ResponseStatus> RemoveBackendAsync(string filePath, CancellationToken token = default)
    {
        return UpdateConfigurationAsync(async () =>
        {
            string configPath = Path.GetFullPath(filePath);
            OperatorConfig config = await LoadOrCreateConfigAsync(configPath, token).ConfigureAwait(false);
            string? backendPath = ResolveBackendPath(configPath, config.OperatorBackendPath);
            if (backendPath is not null)
            {
                // Remove the reference first so it can never point to a file we deleted.
                await WriteJsonAsync(configPath, config with { OperatorBackendPath = null }, token)
                    .ConfigureAwait(false);
                try
                {
                    File.Delete(backendPath);
                }
                catch (DirectoryNotFoundException)
                {
                    // The backend file is already absent.
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    await WriteJsonAsync(configPath, config, CancellationToken.None).ConfigureAwait(false);
                    throw;
                }
            }

            SetBackend(null, null);
        }, token);
    }

    /// <summary>Creates a backend with independent sign-in state using the loaded configuration.</summary>
    public IOperatorBackend CreateBackend()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _createBackend?.Invoke()
            ?? throw new InvalidOperationException("Operator backend is not configured.");
    }

    /// <summary>Creates the configured account adapter when the installed handler supplies one.</summary>
    public IAccountProvider CreateAccountProvider() => CreateAccountProvider(out _);

    /// <summary>Creates an account adapter and returns the same backend instance used by its session.</summary>
    public IAccountProvider CreateAccountProvider(out IOperatorBackend backend)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var config = BackendConfig ?? throw new InvalidOperationException("Operator backend is not configured.");
        var handler = ResolveHandler(config);
        if (handler is not IAccountProviderFactory factory)
        {
            throw new NotSupportedException($"Provider '{handler.ProviderId}' has no account adapter.");
        }

        backend = CreateBackend();
        return factory.CreateAccountProvider(backend);
    }

    /// <summary>Disposes the HTTP clients after all issued backends are finished.</summary>
    public void Dispose()
    {
        _disposed = true;
        SetBackend(null, null);
        foreach (HttpClient client in _clients.Values)
        {
            client.Dispose();
        }

        _clients.Clear();
        _configGate.Dispose();
    }

    private Task<ResponseStatus> SaveConfigurationAsync(string filePath, Func<IOperatorBackendHandler> resolve,
        string provider, IReadOnlyDictionary<string, string> values, CancellationToken token)
    {
        return UpdateConfigurationAsync(async () =>
        {
            string configPath = Path.GetFullPath(filePath);
            OperatorConfig config = await LoadOrCreateConfigAsync(configPath, token).ConfigureAwait(false);
            string? previousBackendPath = ResolveBackendPath(configPath, config.OperatorBackendPath);
            string backendPath = previousBackendPath ?? ResolveBackendPath(configPath, "backend.json")!;
            string relativePath = Path.GetRelativePath(Path.GetDirectoryName(configPath)!, backendPath);
            IOperatorBackendHandler handler = resolve();
            var properties = new Dictionary<string, string>
            {
                ["signin"] = handler.SignInType.ToString(),
                ["providerId"] = handler.ProviderId,
                ["provider"] = provider.Trim()
            };
            foreach (OperatorBackendField field in handler.Fields)
            {
                properties.Add(field.JsonName, values.GetValueOrDefault(field.JsonName)?.Trim() ?? string.Empty);
            }

            JsonElement backendConfig = JsonSerializer.SerializeToElement(properties, _json);
            Func<IOperatorBackend> createBackend = PrepareBackend(config, backendConfig);
            await WriteJsonAsync(backendPath, backendConfig, token).ConfigureAwait(false);
            if (config.OperatorBackendPath != relativePath)
            {
                await WriteJsonAsync(configPath, config with { OperatorBackendPath = relativePath }, token)
                    .ConfigureAwait(false);
            }

            SetBackend(backendConfig, createBackend);
        }, token);
    }

    private async Task<ResponseStatus> UpdateConfigurationAsync(Func<Task> update, CancellationToken token)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        await _configGate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            await update().ConfigureAwait(false);
            return new(true, null);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException
            or ArgumentException or FormatException or InvalidDataException or NotSupportedException)
        {
            return new(false, exception.Message);
        }
        finally
        {
            _configGate.Release();
        }
    }

    private static async Task<OperatorConfig> LoadOrCreateConfigAsync(string configPath, CancellationToken token)
    {
        OperatorConfig config;
        try
        {
            config = await ReadJsonAsync<OperatorConfig>(configPath, token).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            config = new OperatorConfig();
            try
            {
                await WriteJsonAsync(configPath, config, token, overwrite: false).ConfigureAwait(false);
            }
            catch (IOException) when (File.Exists(configPath))
            {
                config = await ReadJsonAsync<OperatorConfig>(configPath, token).ConfigureAwait(false);
            }
        }

        if (config.TimeoutRequestInSec <= 0 || config.TimeoutRequestInSec > int.MaxValue / 1000)
        {
            throw new InvalidDataException("timeoutRequestInSec is outside the supported range.");
        }

        return config;
    }

    private static async Task<T> ReadJsonAsync<T>(string path, CancellationToken token)
    {
        await using var stream = File.OpenRead(path);
        return await JsonSerializer.DeserializeAsync<T>(stream, _json, token).ConfigureAwait(false)
            ?? throw new InvalidDataException($"Config file '{path}' must contain a JSON object.");
    }

    private static async Task WriteJsonAsync<T>(string path, T value, CancellationToken token, bool overwrite = true)
    {
        string directory = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(directory);
        string temporaryPath = Path.Combine(directory, Path.GetRandomFileName());
        try
        {
            await using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await JsonSerializer.SerializeAsync(stream, value, _json, token).ConfigureAwait(false);
            }

            token.ThrowIfCancellationRequested();
            File.Move(temporaryPath, path, overwrite);
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }

    private static string? ResolveBackendPath(string configPath, string? backendPath)
    {
        if (string.IsNullOrWhiteSpace(backendPath))
        {
            return null;
        }

        string directory = Path.GetDirectoryName(configPath)!;
        string fullPath = Path.GetFullPath(backendPath, directory);
        string relativePath = Path.GetRelativePath(directory, fullPath);
        if (Path.IsPathRooted(backendPath) || Path.IsPathRooted(relativePath) || relativePath is "." or ".."
            || relativePath.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            || string.Equals(fullPath, configPath, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("operatorBackendPath must point to a separate file inside the operator config folder.");
        }

        return fullPath;
    }

    private IOperatorBackendHandler GetHandler(string providerId)
    {
        return _handlers.TryGetValue(providerId, out var handler)
            ? handler
            : throw new InvalidDataException($"Provider '{providerId}' is not installed.");
    }

    private IOperatorBackendHandler GetLegacyHandler(SignInType signInType)
    {
        if (signInType == SignInType.UrlAndKey && _handlers.TryGetValue("supabase", out var supabase))
        {
            return supabase;
        }

        var matches = _handlers.Values.Where(handler => handler.SignInType == signInType).ToArray();
        if (matches.Length != 1)
        {
            throw new InvalidDataException($"Sign-in type '{signInType}' requires an explicit installed provider ID.");
        }

        return matches[0];
    }

    private IOperatorBackendHandler ResolveHandler(JsonElement backendConfig)
    {
        if (backendConfig.ValueKind != JsonValueKind.Object
            || !backendConfig.TryGetProperty("signin", out var signIn)
            || signIn.ValueKind != JsonValueKind.String
            || !Enum.TryParse(signIn.GetString(), ignoreCase: true, out SignInType signInType)
            || !string.Equals(signIn.GetString(), signInType.ToString(), StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Backend config must specify a valid signin name.");
        }

        if (!backendConfig.TryGetProperty("providerId", out var id))
        {
            return GetLegacyHandler(signInType);
        }

        if (id.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(id.GetString()))
        {
            throw new InvalidDataException("providerId must be a nonempty string.");
        }

        var handler = GetHandler(id.GetString()!);
        if (handler.SignInType != signInType)
        {
            throw new InvalidDataException($"Provider '{handler.ProviderId}' does not use {signInType}.");
        }

        return handler;
    }

    private Func<IOperatorBackend> PrepareBackend(OperatorConfig config, JsonElement backendConfig)
    {
        Func<HttpClient, IOperatorBackend> create = ResolveHandler(backendConfig).PrepareBackend(backendConfig);
        var settings = (config.AllowAutoRedirect, config.TimeoutRequestInSec);
        if (!_clients.TryGetValue(settings, out var client))
        {
            client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = config.AllowAutoRedirect })
            {
                Timeout = TimeSpan.FromSeconds(config.TimeoutRequestInSec)
            };
            _clients.Add(settings, client);
        }

        return () => create(client);
    }

    private void SetBackend(JsonElement? config, Func<IOperatorBackend>? createBackend)
    {
        BackendConfig = config;
        _createBackend = createBackend;
    }
}
