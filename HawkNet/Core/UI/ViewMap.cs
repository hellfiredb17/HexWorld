using System.Text.Json;

namespace HawkNet.Core.UI;

internal enum Operation
{
    ReplacePage,
    PushPage,
    OpenModal,
    PopPage,
    CloseModal,
    ClearStackExceptTop
}

internal sealed record Instruction(Operation Operation, string? Destination);

internal sealed class ViewMap
{
    private readonly Dictionary<string, ViewKind> _views = new();
    private readonly Dictionary<(string? View, string Action), Instruction> _routes = new();

    internal ViewMap(IEnumerable<string> features)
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
            var properties = step.EnumerateObject().ToArray();
            if (properties.Length != 1)
            {
                throw new FormatException($"Expected one instruction at {path}.");
            }

            var property = properties[0];
            Operation operation = property.Name switch
            {
                "replacePage" => Operation.ReplacePage,
                "pushPage" => Operation.PushPage,
                "openModal" => Operation.OpenModal,
                "popPage" => Operation.PopPage,
                "closeModal" => Operation.CloseModal,
                "clearStackExceptTop" => Operation.ClearStackExceptTop,
                _ => throw new FormatException($"Unsupported instruction {path}.{property.Name}.")
            };

            if (view == null && operation != Operation.ReplacePage)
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

            if (!_routes.TryAdd((view, action), new Instruction(operation, destination)))
            {
                throw new FormatException($"Duplicate action at {path}.");
            }
        }
    }

    internal Instruction Resolve(string? view, string action)
    {
        if (!_routes.TryGetValue((view, action), out var step))
        {
            throw new KeyNotFoundException($"Unknown action {view ?? "entryPoints"}.{action}.");
        }

        return step;
    }
}
