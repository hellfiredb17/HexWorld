namespace HawkNet.Backend;

/// <summary>The outcome of a backend operation. ErrorMessage is empty on success.</summary>
public sealed record ResponseStatus(bool Success, string ErrorMessage);
