using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace VrT3Code.VrRuntime.Settings;

/// <summary>
/// Clean dark styling matching T3 Code's charcoal palette plus Windows 11 dark titlebar interop.
/// </summary>
public static class DarkThemeHelper
{
    public static readonly Color WindowBg = Color.FromArgb(15, 15, 21);
    public static readonly Color CardBg = Color.FromArgb(22, 22, 31);
    public static readonly Color InputBg = Color.FromArgb(30, 30, 42);
    public static readonly Color BorderColor = Color.FromArgb(46, 46, 62);
    public static readonly Color TextPrimary = Color.FromArgb(236, 236, 241);
    public static readonly Color TextMuted = Color.FromArgb(148, 150, 168);
    public static readonly Color AccentGreen = Color.FromArgb(52, 211, 153);
    public static readonly Color AccentAmber = Color.FromArgb(245, 158, 11);
    public static readonly Color PrimaryButtonBg = Color.FromArgb(228, 228, 236);
    public static readonly Color PrimaryButtonFg = Color.FromArgb(15, 15, 21);
    public static readonly Color SecondaryButtonBg = Color.FromArgb(34, 34, 48);

    private const int DwmwaUseImmersiveDarkMode = 20;
    private static int _winFormsInitialized;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    public static void EnsureWinFormsInitialized()
    {
        if (Interlocked.Exchange(ref _winFormsInitialized, 1) == 0)
        {
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
        }
    }

    public static void ShowHelpDialog(string title, string message)
    {
        EnsureWinFormsInitialized();
        MessageBox.Show(message, title, MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    public static void EnableDarkTitleBar(Form form)
    {
        if (!form.IsHandleCreated)
        {
            return;
        }

        try
        {
            int useDark = 1;
            _ = DwmSetWindowAttribute(form.Handle, DwmwaUseImmersiveDarkMode, ref useDark, sizeof(int));
        }
        catch
        {
            // Ignore on older Windows builds without immersive dark mode attribute.
        }
    }

    public static Panel CreateSectionCard(string title, int width, int height, int x, int y)
    {
        var panel = new Panel
        {
            Location = new Point(x, y),
            Size = new Size(width, height),
            BackColor = CardBg,
            Padding = new Padding(14),
        };

        panel.Paint += (_, e) =>
        {
            using var pen = new Pen(BorderColor, 1f);
            e.Graphics.DrawRectangle(pen, 0, 0, panel.Width - 1, panel.Height - 1);
        };

        var header = new Label
        {
            Text = title,
            Location = new Point(14, 10),
            AutoSize = true,
            ForeColor = TextPrimary,
            Font = new Font("Segoe UI Semibold", 10.5f, FontStyle.Bold),
        };
        panel.Controls.Add(header);
        return panel;
    }

    public static Label CreateFieldLabel(string text, int x, int y) => new()
    {
        Text = text,
        Location = new Point(x, y),
        AutoSize = true,
        ForeColor = TextMuted,
        Font = new Font("Segoe UI", 9f),
    };

    public static TextBox CreateTextBox(int x, int y, int width, bool password = false) => new()
    {
        Location = new Point(x, y),
        Width = width,
        BackColor = InputBg,
        ForeColor = TextPrimary,
        BorderStyle = BorderStyle.FixedSingle,
        Font = new Font("Segoe UI", 9.5f),
        UseSystemPasswordChar = password,
    };

    public static ComboBox CreateComboBox(int x, int y, int width) => new()
    {
        Location = new Point(x, y),
        Width = width,
        DropDownStyle = ComboBoxStyle.DropDownList,
        BackColor = InputBg,
        ForeColor = TextPrimary,
        FlatStyle = FlatStyle.Flat,
        Font = new Font("Segoe UI", 9.5f),
    };

    public static Button CreateButton(string text, int x, int y, int width, int height, bool primary = false)
    {
        var btn = new Button
        {
            Text = text,
            Location = new Point(x, y),
            Size = new Size(width, height),
            FlatStyle = FlatStyle.Flat,
            BackColor = primary ? PrimaryButtonBg : SecondaryButtonBg,
            ForeColor = primary ? PrimaryButtonFg : TextPrimary,
            Font = new Font("Segoe UI Semibold", 9.5f),
            Cursor = Cursors.Hand,
        };
        btn.FlatAppearance.BorderColor = primary ? PrimaryButtonBg : BorderColor;
        btn.FlatAppearance.BorderSize = 1;
        return btn;
    }
}
