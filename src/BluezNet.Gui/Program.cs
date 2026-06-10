using Avalonia;

namespace BluezNet.Gui;

internal static class Program
{
    // Avalonia entry point. Keep this minimal — no third-party services should be
    // initialised before AppMain is called.
    [STAThread]
    public static void Main(string[] args) => BuildAvaloniaApp()
        .StartWithClassicDesktopLifetime(args);

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}