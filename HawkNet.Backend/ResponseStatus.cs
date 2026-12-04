namespace HawkNet.Backend;

/// <summary>The outcome of a backend operation. ErrorMessage is null/empty on success.</summary>
public sealed record ResponseStatus(bool Success, string? ErrorMessage);
