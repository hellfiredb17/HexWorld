using System.Text.Json;

namespace ClanIronSim.Bootloader;

/// <summary>Loads a boot configuration and executes its stages in order.</summary>
public abstract class Bootloader<T> : IBootloader<T> where T : IBootLoaderContext
{
    public T Context { get; }

    public List<IBootStage> Stages { get; } = new();

    /// <summary>Creates a bootloader with the context that supplies its config path.</summary>
    protected Bootloader(T context)
    {
        Context = context ?? throw new ArgumentNullException(nameof(context));
    }

    /// <summary>Loads and validates the plan, then runs its stages in order. Returns false on a stage failure and propagates configuration errors and cancellation.</summary>
    public async Task<bool> RunStagesAsync(CancellationToken cancellationToken = default)
    {
        BootloaderConfig config = await LoadConfigAsync(cancellationToken).ConfigureAwait(false);
        var plan = BuildPlan(config, cancellationToken);

        cancellationToken.ThrowIfCancellationRequested();
        Stages.Clear();
        foreach (var entry in plan)
        {
            Stages.Add(entry.Stage);
        }

        foreach (var entry in plan)
        {
            cancellationToken.ThrowIfCancellationRequested();

            BootStageResponse response;
            try
            {
                response = await entry.Stage.RunStageAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                cancellationToken.ThrowIfCancellationRequested();
                ReportStageFailure(entry.Name, exception.Message, exception);
                return false;
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (!response.Success)
            {
                ReportStageFailure(entry.Name, response.ErrorStr ?? "The stage failed without an error message.");
                return false;
            }
        }

        return true;
    }

    /// <summary>Creates a stage without running it, or returns null when the name is unknown.</summary>
    protected abstract IBootStage? CreateStage(string stageName);

    /// <summary>Reports the configured name, message, and any exception from a failed stage.</summary>
    protected abstract void ReportStageFailure(string stageName, string message, Exception? exception = null);

    /// <summary>Loads the JSON config from the context path or throws an error identifying the config problem.</summary>
    protected async Task<BootloaderConfig> LoadConfigAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        string? configPath = Context.ConfigPath;
        if (string.IsNullOrWhiteSpace(configPath))
        {
            throw new InvalidOperationException("The bootloader context must specify a config file path.");
        }

        try
        {
            using var stream = new FileStream(configPath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true);
            return await JsonSerializer.DeserializeAsync<BootloaderConfig>(
                stream, SimJson.Options, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidDataException($"Bootloader config '{configPath}' must contain a JSON object.");
        }
        catch (FileNotFoundException exception)
        {
            throw new FileNotFoundException($"Bootloader config file '{configPath}' was not found.", configPath, exception);
        }
        catch (DirectoryNotFoundException exception)
        {
            throw new DirectoryNotFoundException($"The directory for bootloader config '{configPath}' was not found.", exception);
        }
        catch (UnauthorizedAccessException exception)
        {
            throw new UnauthorizedAccessException($"Access denied reading bootloader config '{configPath}'.", exception);
        }
        catch (IOException exception)
        {
            throw new IOException($"Could not read bootloader config '{configPath}'.", exception);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"Bootloader config '{configPath}' contains invalid JSON. {exception.Message}", exception);
        }
    }

    private List<(string Name, IBootStage Stage)> BuildPlan(BootloaderConfig config, CancellationToken cancellationToken)
    {
        var configuredStages = config.Stages
            ?? throw new InvalidDataException("The bootloader config must contain a Stages list.");
        var plan = new List<(string Name, IBootStage Stage)>(configuredStages.Count);

        for (int index = 0; index < configuredStages.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            BootloaderStageConfig? stageConfig = configuredStages[index];
            if (stageConfig is null || string.IsNullOrWhiteSpace(stageConfig.StageName))
            {
                throw new InvalidDataException($"Stages[{index}].StageName is required.");
            }

            string stageName = stageConfig.StageName;
            if (stageConfig.IsNonBlocking)
            {
                throw new InvalidDataException($"Stages[{index}] ('{stageName}') requests non-blocking execution, which is unsupported.");
            }

            IBootStage stage = CreateStage(stageName)
                ?? throw new InvalidDataException($"Stages[{index}] refers to unknown stage '{stageName}'.");
            plan.Add((stageName, stage));
        }

        return plan;
    }

} // end class
