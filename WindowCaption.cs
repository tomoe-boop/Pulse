using System.Runtime.InteropServices;

namespace Pulse;

internal static class WindowCaption
{
    const int DarkMode = 20, CaptionColor = 35, TextColor = 36;
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(nint hwnd, int attribute, in int value, int size);

    internal static bool Apply(nint hwnd, string theme)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10,0,17763)) return false;
        bool contrast = SystemInformation.HighContrast;
        int Set(int attribute, int value) => DwmSetWindowAttribute(hwnd, attribute, value, sizeof(int));
        Set(OperatingSystem.IsWindowsVersionAtLeast(10,0,18985) ? DarkMode : 19,
            !contrast && theme != "light" ? 1 : 0);
        if (!OperatingSystem.IsWindowsVersionAtLeast(10,0,22000)) return false;

        // Match --header and --text in ui/style.css. DWM takes COLORREF, not RGB.
        var (background, text) = theme switch
        {
            "light" => (0xffffff, 0x191d2c),
            "ocean" => (0x0b1c2e, 0xf0f8ff),
            "plum" => (0x211928, 0xfbf4ff),
            _ => (0x15161b, 0xf6f6fa)
        };
        int ColorRef(int rgb) => contrast ? -1 : ColorTranslator.ToWin32(Color.FromArgb(rgb));
        var captionResult = Set(CaptionColor, ColorRef(background));
        var textResult = Set(TextColor, ColorRef(text));
        return captionResult >= 0 && textResult >= 0;
    }
}
