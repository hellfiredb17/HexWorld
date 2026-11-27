using System.Collections.ObjectModel;
using Avalonia.Controls;
using HawkNet.CoreUx.Common.Infrastructure;

namespace HawkNet.CoreUx.Common.LayerSelection;

internal sealed class LayerSelectionViewModel : ObservableObject
{
    internal static readonly IReadOnlyList<string> AttributeTypes = ["Movement", "Energy", "HitPoints"];

    private readonly LayerSelectionContext _context;
    private string? _selectedTexturePath;
    private string _statusMessage;
    private bool _isBusy;

    /// <summary>Prepares the editable layer and preview from the session context.</summary>
    public LayerSelectionViewModel(LayerSelectionContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _selectedTexturePath = NormalizeOptionalPath(context.InitialTexturePath);
        _statusMessage = "Layer details return when closed";

        foreach (LayerAttributeDefinition attribute in context.InitialAttributes)
        {
            Attributes.Add(new LayerAttributeItemViewModel(attribute.Type, attribute.Value));
        }
    }

    public int LayerNumber => _context.LayerNumber;

    public string HeaderText => $"Layer {LayerNumber}";

    public Control PreviewControl => _context.LayerPreviewAdapter.PreviewControl;

    public ObservableCollection<LayerAttributeItemViewModel> Attributes { get; } = [];

    public int AttributeCount => Attributes.Count;

    public string AttributeCountText => AttributeCount == 1 ? "1 attribute" : $"{AttributeCount} attributes";

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set => SetProperty(ref _isBusy, value);
    }

    public string? SelectedTexturePath => _selectedTexturePath;

    public string MaterialName => string.IsNullOrWhiteSpace(_selectedTexturePath)
        ? "None"
        : Path.GetFileName(_selectedTexturePath);

    public LayerSelectionDefinition CurrentLayer => new(
        LayerNumber,
        _selectedTexturePath,
        Attributes.Select(attribute => attribute.ToDefinition()).ToArray());

    public event EventHandler<LayerUpdatedEventArgs>? Updated;

    public event EventHandler? CloseRequested;

    /// <summary>Applies the initial texture to the layer preview.</summary>
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (await ApplyTextureAsync(_context.InitialTexturePath, cancellationToken))
        {
            StatusMessage = "Layer details return when closed";
        }
    }

    /// <summary>Appends an empty attribute of the default type to the layer.</summary>
    public void AddAttribute()
    {
        Attributes.Add(new LayerAttributeItemViewModel(AttributeTypes[0], string.Empty));
        NotifyAttributesChanged();
        StatusMessage = "Attribute added.";
    }

    /// <summary>Removes the given attribute from the layer.</summary>
    public bool RemoveAttribute(LayerAttributeItemViewModel attribute)
    {
        bool removed = Attributes.Remove(attribute);
        if (removed)
        {
            NotifyAttributesChanged();
            StatusMessage = "Attribute removed.";
        }

        return removed;
    }

    /// <summary>Moves the attribute to the requested position in the layer's attribute list.</summary>
    public bool MoveAttribute(LayerAttributeItemViewModel attribute, int targetIndex)
    {
        int oldIndex = Attributes.IndexOf(attribute);
        if (oldIndex < 0 || Attributes.Count < 2)
        {
            return false;
        }

        targetIndex = Math.Clamp(targetIndex, 0, Attributes.Count - 1);
        if (oldIndex == targetIndex)
        {
            return false;
        }

        Attributes.Move(oldIndex, targetIndex);
        StatusMessage = "Attribute order updated.";
        return true;
    }

    /// <summary>Applies the selected texture to the preview.</summary>
    public async Task<bool> ApplyTextureAsync(string? texturePath, CancellationToken cancellationToken = default)
    {
        if (IsBusy)
        {
            return false;
        }

        string? normalized = NormalizeOptionalPath(texturePath);
        string? previous = _selectedTexturePath;
        IsBusy = true;
        try
        {
            await _context.LayerPreviewAdapter.ApplyTextureAsync(normalized, cancellationToken);
            _selectedTexturePath = normalized;
            OnPropertyChanged(nameof(SelectedTexturePath));
            OnPropertyChanged(nameof(MaterialName));
            StatusMessage = normalized is null ? "Material removed from layer." : $"Material set to {Path.GetFileName(normalized)}.";
            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _selectedTexturePath = previous;
            StatusMessage = $"Layer preview update failed: {exception.Message}";
            return false;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Publishes the current layer definition with the reason for the update.</summary>
    public void Commit(LayerUpdateReason reason)
    {
        Updated?.Invoke(this, new LayerUpdatedEventArgs(CurrentLayer, reason));
        StatusMessage = reason == LayerUpdateReason.Update ? "Layer updated." : "Layer changes applied.";
    }

    /// <summary>Publishes the final layer definition and requests that the editor close.</summary>
    public void RequestClose()
    {
        Commit(LayerUpdateReason.Close);
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Displays the supplied error as the editor's status message.</summary>
    public void ReportError(string message) => StatusMessage = message;

    internal static string NormalizeType(string? type) =>
        AttributeTypes.FirstOrDefault(candidate => string.Equals(candidate, type, StringComparison.OrdinalIgnoreCase))
        ?? AttributeTypes[0];

    private static string? NormalizeOptionalPath(string? path) => string.IsNullOrWhiteSpace(path)
        ? null
        : Path.GetFullPath(path);

    private void NotifyAttributesChanged()
    {
        OnPropertyChanged(nameof(AttributeCount));
        OnPropertyChanged(nameof(AttributeCountText));
        OnPropertyChanged(nameof(CurrentLayer));
    }
}
