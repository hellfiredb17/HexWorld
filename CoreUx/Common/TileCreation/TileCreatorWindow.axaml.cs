using Avalonia.Controls;

namespace HawkNet.CoreUx.Common.TileCreation;

public sealed partial class TileCreatorWindow : Window
{
    private TileCreationDocument? _closedDocument;
    private string? _closedFilePath;
    private bool _finishingClose;
    /// <summary>Initializes the controls for the tile creator window.</summary>
    public TileCreatorWindow()
    {
        InitializeComponent();
        Creator.CloseRequested += (_, _) => Close();
        Creator.Changed += (_, args) => { Title = Creator.FilePath is null ? "Tile Creator" : Path.GetFileName(Creator.FilePath); Changed?.Invoke(this, args); };
        Creator.Saved += (_, args) => { Title = Path.GetFileName(args.FilePath); Saved?.Invoke(this, args); };
        Closed += (_, _) =>
        {
            _closedDocument = Creator.CurrentDocument;
            _closedFilePath = Creator.FilePath;
            Creator.Dispose();
        };
        Closing += OnClosing;
    }
    /// <summary>Opens the tile creator window with the supplied editing context.</summary>
    public TileCreatorWindow(TileCreatorContext context) : this() => Initialize(context);
    public TileCreationDocument? CurrentDocument => _closedDocument ?? Creator.CurrentDocument;
    public string? FilePath => _closedFilePath ?? Creator.FilePath;
    public Task Initialization => Creator.Initialization;
    public event EventHandler<TileChangedEventArgs>? Changed;
    public event EventHandler<TileSavedEventArgs>? Saved;
    /// <summary>Binds the view to the supplied editing context.</summary>
    public void Initialize(TileCreatorContext context) => Creator.Initialize(context);
    /// <summary>Loads the editor document from the specified path and reports whether it succeeded.</summary>
    public Task<bool> LoadAsync(string path, CancellationToken token = default) => Creator.LoadAsync(path, token);
    /// <summary>Writes the current document to the supplied path and reports whether it succeeded.</summary>
    public Task<bool> SaveAsAsync(string path, CancellationToken token = default) => Creator.SaveAsAsync(path, token);
    private async void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (Creator.HasEditor && !_finishingClose)
        {
            e.Cancel = true;
            await Creator.CloseEditorAsync();
            _finishingClose = true;
            Close();
            return;
        }
    }
}
