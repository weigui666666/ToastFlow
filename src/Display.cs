// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Interop;
using F = System.Windows.Forms;

partial class ToastFlow
{
    bool follow, placementQueued;
    double canvasHeight = 432;
    [DllImport("user32.dll")]
    static extern IntPtr MonitorFromPoint(System.Drawing.Point pt, uint flags);
    [DllImport("shcore.dll")]
    static extern int GetDpiForMonitor(IntPtr monitor, int kind, out uint x, out uint y);
    [DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr handle, IntPtr after, int x, int y, int w, int h, uint flags);
    void SetupScreen(F.ContextMenuStrip menu)
    {
        SourceInitialized += (s,e) => {
            var source = PresentationSource.FromVisual(this) as HwndSource;
            if (source != null) source.AddHook(DisplayMessage);
        };
        follow = !testing && Equals(Microsoft.Win32.Registry.GetValue(Pref, "FollowPointer", 0), 1);
        var item = new F.ToolStripMenuItem("在鼠标所在屏幕显示")
        {
            Checked = follow,
            CheckOnClick = true
        };
        item.Click += (s, e) =>
        {
            follow = item.Checked;
            SaveChoice("FollowPointer", follow ? 1 : 0);
            if (IsVisible)
                Place();
        };
        menu.Items.Add(item);
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += DisplayChanged;
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += PreferenceChanged;
        Application.Current.Exit += (s, e) =>
        {
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= DisplayChanged;
            Microsoft.Win32.SystemEvents.UserPreferenceChanged -= PreferenceChanged;
        };
    }

    void PreferenceChanged(object s, Microsoft.Win32.UserPreferenceChangedEventArgs e)
    {
        if (e.Category == Microsoft.Win32.UserPreferenceCategory.Desktop || e.Category == Microsoft.Win32.UserPreferenceCategory.General)
            DisplayChanged(s, e);
    }

    IntPtr DisplayMessage(IntPtr hwnd, int msg, IntPtr wp, IntPtr lp, ref bool handled)
    {
        if (msg == 0x02E0) DisplayChanged(this, EventArgs.Empty); // WM_DPICHANGED
        return IntPtr.Zero;
    }

    void DisplayChanged(object sender, EventArgs e)
    {
        if (Dispatcher.HasShutdownStarted) return;
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(new Action(() => DisplayChanged(null, EventArgs.Empty)));
            return;
        }
        if (placementQueued || testing) return;
        placementQueued = true;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() =>
        {
            placementQueued = false;
            if (IsVisible) Place();
        }));
    }

    void Place(bool redraw = true)
    {
        var screen = follow ? F.Screen.FromPoint(F.Cursor.Position) : F.Screen.PrimaryScreen;
        if (screen == null) return;
        var work = screen.WorkingArea;
        if (work.Width < 100 || work.Height < 100)
            return;
        uint dpi, dy;
        if (GetDpiForMonitor(MonitorFromPoint(new System.Drawing.Point(work.Left + 1, work.Top + 1), 2), 0, out dpi, out dy) != 0 || dpi == 0)
            dpi = 96;
        var p = Placement.Fit(work, dpi);
        if (compositor != null && compositor.Active && (redraw || canvasHeight != p.LogicalHeight))
            ResetFlight();
        canvasHeight = p.LogicalHeight;
        deck.Width = 388;
        deck.Height = canvasHeight;
        var scale = deck.LayoutTransform as ScaleTransform;
        if (scale == null || scale.ScaleX != p.Scale)
            deck.LayoutTransform = new ScaleTransform(p.Scale, p.Scale);
        Width = p.Width * 96.0 / dpi;
        Height = p.Height * 96.0 / dpi;
        var hwnd = new WindowInteropHelper(this).EnsureHandle();
        SetWindowPos(hwnd, IntPtr.Zero, p.X, p.Y, p.Width, p.Height, 0x14);
        if (redraw && IsVisible)
            Draw(0);
    }
}