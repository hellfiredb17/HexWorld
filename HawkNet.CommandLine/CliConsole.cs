namespace HawkNet.CommandLine;

public interface ICliConsole
{
    /// <summary>Writes text to the console without appending a newline.</summary>
    void Write(string value);
    /// <summary>Writes a line of text to the console.</summary>
    void WriteLine(string value = "");
    /// <summary>Reads the next line of console input, returning null at end of input.</summary>
    ValueTask<string?> ReadLineAsync(CancellationToken token = default);
}

public sealed class SystemCliConsole : ICliConsole
{
    public static SystemCliConsole Instance { get; } = new();

    private SystemCliConsole()
    {
    }

    /// <summary>Writes text to the console without appending a newline.</summary>
    public void Write(string value) => Console.Write(value);

    /// <summary>Writes a line of text to the console.</summary>
    public void WriteLine(string value = "") => Console.WriteLine(value);

    /// <summary>Reads the next line of console input, returning null at end of input.</summary>
    public ValueTask<string?> ReadLineAsync(CancellationToken token = default) => Console.In.ReadLineAsync(token);
}
