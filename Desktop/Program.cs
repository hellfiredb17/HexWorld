using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using ClanIronSim.CoreUx.Client;
using ClanIronSim.CoreUx.Server;
using ClanIronSim.CoreUx.WorldBuilder;
using ClanIronSim.HawkNet;
using HawkNet.Core;
using HawkNet.CoreUx.Client.World;
using HawkNet.CoreUx;
using HawkNet.CoreUx.Client.Services;
using HawkNet.CoreUx.Client.ViewModels;
using HawkNet.CoreUx.Client.Views;
using HawkNet.CoreUx.Common.Services;
using HawkNet.CoreUx.Common.LayerSelection;
using HawkNet.CoreUx.Common.TileCreation;
using HawkNet.CoreUx.Common.TextureSelection;
using HawkNet.CoreUx.Server.Services;
using HawkNet.CoreUx.Server.ViewModels;
using HawkNet.CoreUx.Server.Views;
using HawkNet.Desktop.Services;
using HawkNet.Desktop.Views;
using HawkNet.Core.UI;
using HawkNet.Desktop.UI;
using System.Diagnostics;

namespace HawkNet.Desktop;

internal static class Program
{
    /// <summary>Starts the desktop application with the supplied arguments.</summary>
    [STAThread]
    public static void Main(string[] args)
    {
        string startupLogPath = Path.Combine(AppContext.BaseDirectory, "hawknet-startup.log");
        Trace.Listeners.Add(new TextWriterTraceListener(startupLogPath));
        Trace.AutoFlush = true;
        string? tool = args.Select(arg => arg.ToLowerInvariant()).FirstOrDefault(arg =>
            arg is "tile-creator" or "layer-selector" or "texture-selector" or "section-editor" or "tile-editor");
        App.CreateMainWindow = tool is null && args.Contains("client", StringComparer.OrdinalIgnoreCase)
            ? CreateClientMainWindow
            : () => CreateServerMainWindow(new OperatorDirectoryView(), tool);

        try
        {
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        catch (Exception exception)
        {
            Trace.TraceError(exception.ToString());
            throw;
        }
    }

    /// <summary>Creates the Avalonia application builder with HawkNet's desktop settings.</summary>
    public static AppBuilder BuildAvaloniaApp()
    {
        return AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .With(new Win32PlatformOptions
            {
                // WinUIComposition can deadlock during native dropdown/window disposal.
                // Keep GPU composition without using that teardown path.
                CompositionMode = [Win32CompositionMode.DirectComposition, Win32CompositionMode.RedirectionSurface]
            })
            .WithInterFont()
            .LogToTrace();
    }

    private static MainViewModel CreateMainViewModel(OperatorDirectoryView home)
    {
        string baseDirectory = AppContext.BaseDirectory;
        string flowConfigPath = Path.Combine(baseDirectory, "Config", "desktop-flow.json");
        string serverConfigPath = Path.Combine(baseDirectory, "Config", "game-server.json");

        var serverLauncher = new DesktopServerLauncher(configureServer: builder =>
        {
            builder.AddModule(new ClanIronSimMatchModule());
            builder.AddService<IServerWorldMonitorProvider>(new ClanIronServerWorldMonitorProvider());
        }, getDirectoryBackend: () => home.SignedInBackend);
        return new MainViewModel(
            ScreenFlowConfigLoader.LoadOrDefault(flowConfigPath),
            ServerConfigLoader.LoadOrDefault(serverConfigPath),
            serverLauncher,
            () => new DesktopChatLobbyRuntime(serverLauncher.ActiveHost),
            () => new DesktopServerMatchRuntime(serverLauncher.ActiveHost),
            CreateDesktopTools(), home);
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

    internal static MainView CreateServerMainWindow(OperatorDirectoryView home, string? startupTool = null)
    {
        MainViewModel viewModel = CreateMainViewModel(home);
        var window = new MainView { DataContext = viewModel };
        string mapPath = Path.Combine(AppContext.BaseDirectory, "Config", "operator-ui.json");
        var stagehand = new ViewStagehand(new DesktopViewHost(home.ResolveView), [File.ReadAllText(mapPath)], home.AccountFlow.Handlers);
        home.AttachNavigation(stagehand, stagehand.StartAsync("Startup"));
        window.Closed += async (_, _) =>
        {
            home.CancelAccountOperations();
            await stagehand.ShutdownAsync();
        };
        home.CreateInstanceRequested += () => viewModel.MainMenu.CreateServerCommand.Execute(null);
        home.WorldBuilderRequested += () => viewModel.OpenTool(new ClanIronWorldBuilderTool());
        home.TileCreatorRequested += () => viewModel.OpenTool(new DesktopTileCreatorTool(CreateTileCreatorContext));
        home.FindLobbyRequested += () => viewModel.MainMenu.FindLobbyCommand.Execute(null);
        viewModel.FindLobbyRequested += (_, _) => ReplaceMainWindow(CreateClientMainWindow(startAtMainMenu: false));
        if (startupTool is not null)
        {
            home.SignedIn += OpenStartupTool;
        }

        return window;

        void OpenStartupTool()
        {
            home.SignedIn -= OpenStartupTool;
            switch (startupTool)
            {
                case "tile-editor": viewModel.OpenTool(new ClanIronWorldBuilderTool(WorldBuilderStartPage.TileEditor)); break;
                case "section-editor": viewModel.OpenTool(new ClanIronWorldBuilderTool(WorldBuilderStartPage.SectionEditor)); break;
                case "tile-creator": _ = CreateTileCreatorWindow().ShowDialog(window); break;
                case "layer-selector": _ = CreateLayerSelectionWindow().ShowDialog(window); break;
                case "texture-selector": _ = CreateTextureSelectorWindow().ShowDialog(window); break;
            }
        }
    }

    private static ClientMainView CreateClientMainWindow()
    {
        return CreateClientMainWindow(startAtMainMenu: false);
    }

    private static ClientMainView CreateClientMainWindow(bool startAtMainMenu)
    {
        string baseDirectory = AppContext.BaseDirectory;
        string clientConfigPath = Path.Combine(baseDirectory, "Config", "game-client.json");
        string worldViewerConfigPath = Path.Combine(baseDirectory, "Config", "world-viewer.json");
        var logger = new NetLogger();
        var clientLauncher = new DesktopClientLauncher(clientConfigPath, logger);
        var viewModel = new ClientMainViewModel(
            ClientConfigLoader.LoadOrDefault(clientConfigPath),
            clientLauncher,
            clientLauncher,
            () => new DesktopClientChatLobbyRuntime(clientLauncher.ActiveClient),
            () => new ClanIronClientMatchRuntime(clientLauncher.ActiveClient),
            startAtMainMenu,
            new DesktopClientServerDiscovery(),
            logger,
            WorldViewerConfigLoader.LoadOrDefault(worldViewerConfigPath),
            CreateDesktopTools());
        viewModel.CreateServerRequested += (_, _) => ReplaceMainWindow(CreateServerMainWindow(new OperatorDirectoryView()));

        return new ClientMainView
        {
            DataContext = viewModel
        };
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

