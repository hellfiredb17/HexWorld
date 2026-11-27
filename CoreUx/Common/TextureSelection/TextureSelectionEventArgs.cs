namespace HawkNet.CoreUx.Common.TextureSelection;

public sealed class TextureSelectionChangedEventArgs : EventArgs
{
    /// <summary>Records the path selected for the texture.</summary>
    public TextureSelectionChangedEventArgs(string? texturePath) => TexturePath = texturePath;

    public string? TexturePath { get; }
}

public sealed class TextureSelectionSavedEventArgs : EventArgs
{
    /// <summary>Records the saved document and its destination.</summary>
    public TextureSelectionSavedEventArgs(string filePath, TextureSelectionDocument document)
    {
        FilePath = filePath;
        Document = document;
    }

    public string FilePath { get; }

    public TextureSelectionDocument Document { get; }
}
