using Avalonia;
using HawkNet.CoreUx;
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
        App.CreateMainWindow = () => DesktopHost.CreateMainWindow(args);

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
}
