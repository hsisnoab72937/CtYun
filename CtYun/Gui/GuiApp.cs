using Avalonia;
using Avalonia.Fonts.Inter;

namespace CtYun.Gui;

internal static class GuiApp
{
    public static void Run(string[] args)
    {
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    private static AppBuilder BuildAvaloniaApp()
    {
        return AppBuilder
            .Configure<App>()
            .UsePlatformDetect()
            .WithInterFont();
    }
}
