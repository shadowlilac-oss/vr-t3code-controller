using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using WinForms = System.Windows.Forms;

namespace VrT3Code.VrRuntime.Settings;

/// <summary>
/// Windows 11 immersive dark titlebar interop, tray icon helper, and one-time WinForms/DPI bootstrap.
/// </summary>
public static class DarkThemeHelper
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaWindowCornerPreference = 33;
    private const int DwmwaBorderColor = 34;
    private const int DwmwaCaptionColor = 35;
    private const int DwmwcpRound = 2;

    private static int _winFormsInitialized;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    public static void EnsureWinFormsInitialized()
    {
        if (Interlocked.Exchange(ref _winFormsInitialized, 1) == 0)
        {
            WinForms.Application.SetHighDpiMode(WinForms.HighDpiMode.PerMonitorV2);
            WinForms.Application.EnableVisualStyles();
            WinForms.Application.SetCompatibleTextRenderingDefault(false);
        }
    }

    public static void EnableDarkTitleBar(WinForms.Form form)
    {
        if (form.IsHandleCreated)
        {
            ApplyDarkChrome(form.Handle);
        }
    }

    public static void EnableDarkTitleBar(Window window)
    {
        IntPtr handle = new WindowInteropHelper(window).Handle;
        if (handle != IntPtr.Zero)
        {
            ApplyDarkChrome(handle);
        }
    }

    public static Icon LoadTrayIcon()
    {
        try
        {
            string? exePath = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath))
            {
                Icon? extracted = Icon.ExtractAssociatedIcon(exePath);
                if (extracted is not null)
                {
                    return extracted;
                }
            }
        }
        catch
        {
            // Fallback below.
        }

        return SystemIcons.Application;
    }

    public static void ShowHelpDialog(string title, string message)
    {
        EnsureWinFormsInitialized();
        WinForms.MessageBox.Show(message, title, WinForms.MessageBoxButtons.OK, WinForms.MessageBoxIcon.Information);
    }

    private static void ApplyDarkChrome(IntPtr hwnd)
    {
        try
        {
            int useDark = 1;
            _ = DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref useDark, sizeof(int));

            int roundCorners = DwmwcpRound;
            _ = DwmSetWindowAttribute(hwnd, DwmwaWindowCornerPreference, ref roundCorners, sizeof(int));

            // COLORREF is 0x00BBGGRR matching #0B0B10 canvas and #252536 window edge
            int captionColor = 0x00100B0B;
            _ = DwmSetWindowAttribute(hwnd, DwmwaCaptionColor, ref captionColor, sizeof(int));

            int borderColor = 0x00362525;
            _ = DwmSetWindowAttribute(hwnd, DwmwaBorderColor, ref borderColor, sizeof(int));
        }
        catch
        {
            // Ignore on Windows 10 builds without DWM corner/caption color attributes.
        }
    }
}
