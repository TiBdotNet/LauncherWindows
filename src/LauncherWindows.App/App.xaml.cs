using LauncherWindows.App.Services;
using Microsoft.UI.Xaml;

namespace LauncherWindows.App;

public partial class App : Application
{
    private AppController? _controller;

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, e) =>
        {
            AppServices.Log.LogError("Unhandled UI exception", e.Exception);
            e.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex)
            {
                AppServices.Log.LogError("Unhandled exception", ex);
            }
        };
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _controller = new AppController(AppServices.CreateDefault());
        _controller.Start();
    }
}
