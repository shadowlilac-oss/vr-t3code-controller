using System.Drawing;
using System.Windows.Forms;
using VrT3Code.Domain.Ports;
using VrT3Code.Rendering.Layout;
using VrT3Code.VrRuntime.Settings;

namespace VrT3Code.VrRuntime.Desktop;

/// <summary>
/// Clean dark desktop preview window showing the exact Top Base Bar and Bottom Hinged Drawer.
/// Used when --desktop is passed or when opened from the Settings window or system tray.
/// </summary>
public sealed class DesktopPreviewForm : Form
{
    private const int Pad = 14;
    private const int Gap = 10;
    private const float ScaleFactor = 0.52f;

    private readonly DesktopPanelControl _topBarControl;
    private readonly DesktopPanelControl _drawerControl;
    private bool _drawerVisible = true;

    public DesktopPreviewForm(string title, Action<PanelPointerInput> onPointer)
    {
        Text = title;
        BackColor = Color.FromArgb(9, 9, 13);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        DoubleBuffered = true;
        HandleCreated += (_, _) => DarkThemeHelper.EnableDarkTitleBar(this);

        int topW = (int)MathF.Round(PanelMetrics.TopBarWidth * ScaleFactor);
        int topH = (int)MathF.Round(PanelMetrics.TopBarHeight * ScaleFactor);
        int drawerW = (int)MathF.Round(PanelMetrics.DrawerWidth * ScaleFactor);
        int drawerH = (int)MathF.Round(PanelMetrics.DrawerHeight * ScaleFactor);

        _topBarControl = new DesktopPanelControl(OverlayPanelSurface.TopBar, PanelMetrics.TopBarWidth, PanelMetrics.TopBarHeight, onPointer)
        {
            Location = new Point(Pad, Pad),
            Size = new Size(topW, topH),
        };

        _drawerControl = new DesktopPanelControl(OverlayPanelSurface.BottomDrawer, PanelMetrics.DrawerWidth, PanelMetrics.DrawerHeight, onPointer)
        {
            Location = new Point(Pad, Pad + topH + Gap),
            Size = new Size(drawerW, drawerH),
        };

        Controls.Add(_topBarControl);
        Controls.Add(_drawerControl);
        UpdateWindowHeight();
    }

    public void SubmitTopBar(FrameBufferView frame)
    {
        _topBarControl.Present(frame);
    }

    public void SubmitDrawer(FrameBufferView frame, bool visible)
    {
        if (_drawerVisible != visible)
        {
            _drawerVisible = visible;
            _drawerControl.Visible = visible;
            UpdateWindowHeight();
        }

        if (visible)
        {
            _drawerControl.Present(frame);
        }
    }

    private void UpdateWindowHeight()
    {
        int width = (Pad * 2) + _topBarControl.Width;
        int height = _drawerVisible
            ? (Pad * 2) + _topBarControl.Height + Gap + _drawerControl.Height
            : (Pad * 2) + _topBarControl.Height;
        ClientSize = new Size(width, height);
    }
}
