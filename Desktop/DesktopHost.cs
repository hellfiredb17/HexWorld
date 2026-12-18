using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using ClanIronSim.CoreUx.Client;
using ClanIronSim.CoreUx.WorldBuilder;
using HawkNet.Core;
using HawkNet.CoreUx.Client.World;
using HawkNet.CoreUx.Client.Services;
using HawkNet.CoreUx.Client.ViewModels;
using HawkNet.CoreUx.Client.Views;
using HawkNet.CoreUx.Common.Services;
using HawkNet.CoreUx.Common.LayerSelection;
using HawkNet.CoreUx.Common.TileCreation;
using HawkNet.CoreUx.Common.TextureSelection;
using HawkNet.Desktop.Services;
using HawkNet.Desktop.Views;
using HawkNet.Core.UI;
using HawkNet.Desktop.UI;
using System.Diagnostics;

namespace HawkNet.Desktop;

internal static class DesktopHost
{
    internal static Window CreateMainWindow(string[] args)
    {
        string? tool = args.Select(arg => arg.ToLowerInvariant()).FirstOrDefault(arg =>
            arg is "tile-creator" or "layer-selector" or "texture-selector" or "section-editor" or "tile-editor");
        return tool is null && args.Contains("client", StringComparer.OrdinalIgnoreCase)
            ? CreateClientMainWindow()
            : CreateServerMainWindow(new OperatorDirectoryView(), tool);
    }

    internal static Window CreateServerMainWindow(OperatorDirectoryView home, string? startupTool = null,
        string? map = null, string entryPoint = "Startup")
    {
        var window = new Window
        {
            Title = "HawkNet",
            Width = 1180,
            Height = 820,
            MinWidth = 860,
            MinHeight = 620,
            Content = home
        };

        var tools = new Dictionary<string, Func<Control>>
        {
            ["WorldBuilder"] = () => new ClanIronWorldBuilderTool().CreateView(home.ReturnFromTool),
            ["TileCreator"] = () => new DesktopTileCreatorTool(CreateTileCreatorContext).CreateView(home.ReturnFromTool),
            ["TileEditor"] = () => new ClanIronWorldBuilderTool(WorldBuilderStartPage.TileEditor).CreateView(home.ReturnFromTool),
            ["SectionEditor"] = () => new ClanIronWorldBuilderTool(WorldBuilderStartPage.SectionEditor).CreateView(home.ReturnFromTool)
        };

        ViewActionHandler Dialog(Func<Window> create) => async (_, token) =>
        {
            token.ThrowIfCancellationRequested();
            await create().ShowDialog(window);
            return new("Closed");
        };

        var handlers = new Dictionary<string, ViewActionHandler>(home.Handlers)
        {
            ["TileCreatorDialog"] = Dialog(CreateTileCreatorWindow),
            ["TextureSelectorDialog"] = Dialog(CreateTextureSelectorWindow),
            ["LayerSelectorDialog"] = Dialog(CreateLayerSelectionWindow),
            ["OpenClient"] = (_, token) =>
            {
                token.ThrowIfCancellationRequested();
                ReplaceMainWindow(CreateClientMainWindow());
                return Task.FromResult(new ViewActionResult("Opened"));
            }
        };
        map ??= File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Config", "desktop-ui.json"));
        var stagehand = new ViewStagehand(new DesktopViewHost(home.ResolveView, window, home, tools), [map], handlers);
        home.AttachNavigation(stagehand, startupTool, entryPoint);
        bool closing = false;
        bool shutdownComplete = false;
        window.Closing += async (_, args) =>
        {
            if (shutdownComplete)
            {
                return;
            }
            args.Cancel = true;
            if (closing)
            {
                return;
            }
            closing = true;
            await Task.Yield();
            home.CancelAccountOperations();
            try
            {
                await Task.WhenAll(stagehand.ShutdownAsync(), home.GameManagement.ShutdownAsync());
            }
            catch (Exception ex)
            {
                Trace.TraceError(ex.ToString());
            }
            shutdownComplete = true;
            window.Close();
        };
        return window;
    }

    private static TextureSelectorWindow CreateTextureSelectorWindow()
    {
        string? assetDirectory = FindRepositoryDirectory("ClanIronSim.CoreUx", "Assets");
        string? initialTexture = assetDirectory is null ? null : Path.Combine(assetDirectory, "forest-floor-tile.png");
        return new TextureSelectorWindow(new TextureSelectorContext(new TextureSelectorDemoPreviewAdapter())
        {
            InitialDirectory = assetDirectory,
            InitialTexturePath = initialTexture,
            PreviewInteractionHint = "Drag to rotate  •  Scroll to zoom"
        });
    }

    private static LayerSelectionWindow CreateLayerSelectionWindow()
    {
        string? assetDirectory = FindRepositoryDirectory("ClanIronSim.CoreUx", "Assets");
        return new LayerSelectionWindow(new LayerSelectionContext(
            layerNumber: 0,
            layerPreviewAdapter: new TextureSelectorDemoPreviewAdapter(tileWidth: 4.2, tileHeight: 3.8),
            textureSelectorPreviewAdapterFactory: static () => new TextureSelectorDemoPreviewAdapter())
        {
            InitialTextureDirectory = assetDirectory,
            TexturePreviewInteractionHint = "Drag to rotate  •  Scroll to zoom"
        });
    }

    private static TileCreatorWindow CreateTileCreatorWindow()
    {
        return new TileCreatorWindow(CreateTileCreatorContext());
    }

    private static ICoreUxTool[] CreateDesktopTools() =>
        [new ClanIronWorldBuilderTool(), new DesktopTileCreatorTool(CreateTileCreatorContext)];

    private static TileCreatorContext CreateTileCreatorContext()
    {
        return new TileCreatorContext(static model => new TextureSelectorDemoPreviewAdapter(tileWidth: 5.8, tileHeight: 5.2, model: model))
        {
            InitialDirectory = Path.GetDirectoryName(FindRepositoryDirectory("CoreUx")) ?? AppContext.BaseDirectory,
            InitialTextureDirectory = FindRepositoryDirectory("ClanIronSim.CoreUx", "Assets"),
            TexturePreviewInteractionHint = "Drag to rotate  •  Scroll to zoom"
        };
    }

    private static string? FindRepositoryDirectory(params string[] relativeSegments)
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null)
        {
            string candidate = relativeSegments.Aggregate(directory.FullName, Path.Combine);
            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        return null;
    }

    private static ClientMainView CreateClientMainWindow()
    {
        string baseDirectory = AppContext.BaseDirectory;
        string clientConfigPath = Path.Combine(baseDirectory, "Config", "game-client.json");
        string worldViewerConfigPath = Path.Combine(baseDirectory, "Config", "world-viewer.json");
        var logger = new NetLogger();
        var clientLauncher = new DesktopClientLauncher(clientConfigPath, logger);
        var discovery = new DesktopClientServerDiscovery();
        var viewModel = new ClientMainViewModel(
            ClientConfigLoader.LoadOrDefault(clientConfigPath),
            clientLauncher,
            clientLauncher,
            () => new DesktopClientChatLobbyRuntime(clientLauncher.ActiveClient),
            () => new ClanIronClientMatchRuntime(clientLauncher.ActiveClient),
            startAtMainMenu: false,
            discovery,
            logger,
            WorldViewerConfigLoader.LoadOrDefault(worldViewerConfigPath),
            CreateDesktopTools());
        viewModel.CreateServerRequested += (_, _) =>
            ReplaceMainWindow(CreateServerMainWindow(new OperatorDirectoryView(), entryPoint: "ClientReturn"));

        var window = new ClientMainView
        {
            DataContext = viewModel
        };
        window.Closed += (_, _) => discovery.Dispose();
        return window;
    }

    private static void ReplaceMainWindow(Avalonia.Controls.Window window)
    {
        if (Avalonia.Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            Avalonia.Controls.Window? previousWindow = desktop.MainWindow;
            desktop.MainWindow = window;
            window.Show();
            previousWindow?.Close();
        }
    }
}
