using System.Text.Json;

namespace HawkNet.Core.UI;

internal enum Operation
{
    Run,
    Stay,
    ReplacePage,
    PushPage,
    OpenModal,
    PopPage,
    CloseModal,
    ClearStackExceptTop
}

internal sealed record Instruction(Operation Operation, string? Destination, IReadOnlyDictionary<string, Instruction>? Branches = null);

internal sealed class ViewMap
{
    private readonly Dictionary<string, ViewKind> _views = new();
    private readonly Dictionary<string, int> _minimumDisplay = new();
    private readonly Dictionary<(string? View, string Action), Instruction> _routes = new();

    internal ViewMap(IEnumerable<string> features, IReadOnlyDictionary<string, ViewActionHandler> handlers)
    {
        var definitions = new List<(string? View, string Action, JsonElement Step)>();
        foreach (string json in features)
        {
            using var document = JsonDocument.Parse(json);
            foreach (var group in document.RootElement.EnumerateObject())
            {
                foreach (var item in group.Value.EnumerateObject())
                {
                    if (group.Name == "entryPoints")
                    {
                        definitions.Add((null, item.Name, item.Value.Clone()));
                        continue;
                    }

                    ViewKind kind = group.Name switch
                    {
                        "pages" => ViewKind.Page,
                        "modals" => ViewKind.Modal,
                        _ => throw new FormatException($"Unsupported map section {group.Name}.")
                    };
                    if (!_views.TryAdd(item.Name, kind))
                    {
                        throw new FormatException($"Duplicate view {item.Name}.");
                    }

                    int minimum = 0;
                    if (item.Value.TryGetProperty("minimumDisplayMilliseconds", out var duration)
                        && (duration.ValueKind != JsonValueKind.Number || !duration.TryGetInt32(out minimum) || minimum < 0))
                    {
                        throw new FormatException($"Invalid minimumDisplayMilliseconds on {item.Name}.");
                    }

                    _minimumDisplay.Add(item.Name, minimum);
                    foreach (var action in item.Value.GetProperty("actions").EnumerateObject())
                    {
                        definitions.Add((item.Name, action.Name, action.Value.Clone()));
                    }
                }
            }
        }

        foreach (var (view, action, step) in definitions)
        {
            string path = $"{view ?? "entryPoints"}.{action}";
            if (!_routes.TryAdd((view, action), Parse(step, path, view == null, handlers)))
            {
                throw new FormatException($"Duplicate action at {path}.");
            }
        }
    }

    internal int MinimumDisplayMilliseconds(string viewId) => _minimumDisplay[viewId];

    internal Instruction Resolve(string? view, string action)
    {
        if (!_routes.TryGetValue((view, action), out var step))
        {
            throw new KeyNotFoundException($"Unknown action {view ?? "entryPoints"}.{action}.");
        }

        return step;
    }

    private Instruction Parse(JsonElement step, string path, bool entryPoint, IReadOnlyDictionary<string, ViewActionHandler> handlers)
    {
        if (step.TryGetProperty("run", out var run))
        {
            string? name = run.GetString();
            if (name == null || !handlers.ContainsKey(name) || !step.TryGetProperty("branchOnResult", out var outcomes)
                || outcomes.ValueKind != JsonValueKind.Object || step.EnumerateObject().Count() != 2)
            {
                throw new FormatException($"Invalid handler or branches at {path}.");
            }

            var branches = new Dictionary<string, Instruction>();
            foreach (var outcome in outcomes.EnumerateObject())
            {
                if (!branches.TryAdd(outcome.Name, Parse(outcome.Value, $"{path}.{outcome.Name}", entryPoint, handlers)))
                {
                    throw new FormatException($"Duplicate outcome {path}.{outcome.Name}.");
                }
            }
            return new Instruction(Operation.Run, name, branches);
        }

        var properties = step.EnumerateObject().ToArray();
        if (properties.Length != 1)
        {
            throw new FormatException($"Expected one instruction at {path}.");
        }

        var property = properties[0];
        Operation operation = property.Name switch
        {
            "stay" => Operation.Stay,
            "replacePage" => Operation.ReplacePage,
            "pushPage" => Operation.PushPage,
            "openModal" => Operation.OpenModal,
            "popPage" => Operation.PopPage,
            "closeModal" => Operation.CloseModal,
            "clearStackExceptTop" => Operation.ClearStackExceptTop,
            _ => throw new FormatException($"Unsupported instruction {path}.{property.Name}.")
        };

        if (entryPoint && operation != Operation.ReplacePage)
        {
            throw new FormatException($"Expected replacePage at {path}.");
        }

        string? destination = null;
        if (operation is Operation.ReplacePage or Operation.PushPage or Operation.OpenModal)
        {
            destination = property.Value.GetString();
            var expected = operation == Operation.OpenModal ? ViewKind.Modal : ViewKind.Page;
            if (destination == null || !_views.TryGetValue(destination, out var kind) || kind != expected)
            {
                throw new FormatException($"Unknown {expected} '{destination}' at {path}.");
            }
        }
        else if (property.Value.ValueKind != JsonValueKind.True &&
            (property.Value.ValueKind != JsonValueKind.Object || property.Value.EnumerateObject().Any()))
        {
            throw new FormatException($"Invalid arguments at {path}.");
        }

        return new Instruction(operation, destination);
    }
}
