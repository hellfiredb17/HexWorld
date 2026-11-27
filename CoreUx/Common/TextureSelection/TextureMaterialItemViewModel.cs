using Avalonia.Media.Imaging;
using HawkNet.CoreUx.Common.Infrastructure;

namespace HawkNet.CoreUx.Common.TextureSelection;

internal sealed class TextureMaterialItemViewModel : ObservableObject, IDisposable
{
    private bool _isSelected;

    /// <summary>Creates a material list entry with its path, label, and thumbnail.</summary>
    public TextureMaterialItemViewModel(string displayName, string? filePath, Bitmap? thumbnail)
    {
        DisplayName = displayName;
        FilePath = filePath;
        Thumbnail = thumbnail;
    }

    public string DisplayName { get; }

    public string? FilePath { get; }

    public Bitmap? Thumbnail { get; }

    public bool IsNone => FilePath is null;

    public bool HasThumbnail => Thumbnail is not null;

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    /// <summary>Releases the material thumbnail.</summary>
    public void Dispose() => Thumbnail?.Dispose();
}
