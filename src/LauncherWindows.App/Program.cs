using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;

namespace LauncherWindows.App;

/// <summary>Custom entry point: enforces a single running dock per user session.</summary>
public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Contains("--restore-desktop-icons", StringComparer.OrdinalIgnoreCase))
        {
            // Run by the uninstaller: the dock may have hidden the desktop icons, give them back.
            new Infrastructure.Shell.DesktopIconsService().SetVisible(true);
            return 0;
        }

        WinRT.ComWrappersSupport.InitializeComWrappers();

        var instance = AppInstance.FindOrRegisterForKey("LauncherWindows.Dock");
        if (!instance.IsCurrent)
        {
            // Another dock is already running; a second one would fight over position and state.json.
            return 0;
        }

        Application.Start(callbackParams =>
        {
            var context = new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread());
            SynchronizationContext.SetSynchronizationContext(context);
            _ = new App();
        });
        return 0;
    }
}
