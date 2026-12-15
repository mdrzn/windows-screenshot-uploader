using Microsoft.Win32;

namespace ScreenshotUploader;

static class PaletteTheme
{
    internal static bool Light { get; set; } = Read();
    internal static void Refresh() { if (!Store.Demo) Light = Read(); }
    static bool Read()
    {
        if (SystemInformation.HighContrast) return SystemColors.Window.GetBrightness() > .5f;
        try { return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 0) is 1; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return false; }
    }
    internal static Color Background => Light ? Color.White : Color.FromArgb(30, 30, 34);
    internal static Color Surface => Light ? Color.FromArgb(243, 243, 247) : Color.FromArgb(44, 44, 50);
    internal static Color Text => Light ? Color.FromArgb(31, 31, 39) : Color.FromArgb(244, 244, 248);
    internal static Color Muted => Light ? Color.FromArgb(96, 95, 108) : Color.FromArgb(176, 175, 188);
    internal static Color Violet => Light ? Color.FromArgb(98, 56, 203) : Color.FromArgb(178, 150, 255);
    internal static Color Highlight => Light ? Color.FromArgb(237, 231, 254) : Color.FromArgb(64, 49, 102);
    internal static Color Line => Light ? Color.FromArgb(225, 224, 232) : Color.FromArgb(58, 57, 64);
}
