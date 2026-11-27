namespace HawkNet.CoreUx.Common.LayerSelection;

public enum LayerUpdateReason
{
    Update,
    Close
}

public sealed class LayerUpdatedEventArgs : EventArgs
{
    /// <summary>Captures the layer definition and the reason for its update.</summary>
    public LayerUpdatedEventArgs(LayerSelectionDefinition layer, LayerUpdateReason reason)
    {
        Layer = layer;
        Reason = reason;
    }

    public LayerSelectionDefinition Layer { get; }

    public LayerUpdateReason Reason { get; }
}
