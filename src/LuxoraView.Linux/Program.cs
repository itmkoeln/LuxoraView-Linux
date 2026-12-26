using Avalonia;

namespace LuxoraView;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        App.StartArgs = args;
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args, Avalonia.Controls.ShutdownMode.OnMainWindowClose);
    }

    public static AppBuilder BuildAvaloniaApp()
    {
        var hw = true;
        try { Services.SettingsStore.Load(); hw = Services.SettingsStore.Current.HardwareAcceleration; } catch { }

        return AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .With(new X11PlatformOptions
            {
                // Software-Rendering, wenn die GPU-Beschleunigung in den Einstellungen abgeschaltet ist
                RenderingMode = hw
                    ? new[] { X11RenderingMode.Glx, X11RenderingMode.Egl, X11RenderingMode.Software }
                    : new[] { X11RenderingMode.Software },
                WmClass = "luxoraview"
            })
            .LogToTrace();
    }
}
