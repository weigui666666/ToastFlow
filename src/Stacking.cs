// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

partial class ToastFlow
{
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(System.Drawing.Point pt);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)]
    static extern int GetClassName(IntPtr h, System.Text.StringBuilder text, int size);

    readonly DispatcherTimer stackTimer = new DispatcherTimer();
    int ticksLeft, retries;
    bool MenuShowing { get { return menuOpen || (tray.ContextMenuStrip != null && tray.ContextMenuStrip.Visible); } }
    void SetupStacking()
    {
        stackTimer.Interval = TimeSpan.FromMilliseconds(250);
        IsVisibleChanged += (s,e) => { if (!IsVisible) stackTimer.Stop(); };
        stackTimer.Tick += (s,e) =>
        {
            if (--ticksLeft <= 0) stackTimer.Stop();
            if (!IsVisible || MenuShowing || !IsLoaded || (compositor!=null && compositor.Active)) return;
            var self = new WindowInteropHelper(this).Handle;
            for (int i = 0; i < (expanded ? shown : 1); i++)
            {
                var h = AtCard(i);
                if (h == IntPtr.Zero || h == self || GetAncestor(h, 3) == self) continue;
                var name = new System.Text.StringBuilder(128);
                if (GetClassName(h, name, name.Capacity) == 0) continue;
                switch (name.ToString())
                {
                    case "#32768": case "tooltips_class32": case "Shell_TrayWnd":
                    case "Shell_SecondaryTrayWnd": case "WorkerW": case "Progman": continue;
                }
                Promote();
                if (--retries == 0) stackTimer.Stop();
                break;
            }
        };
    }

    IntPtr AtCard(int i)
    {
        var b = layers[i];
        if (!b.IsVisible || b.ActualWidth <= 0) return IntPtr.Zero;
        var p = b.PointToScreen(new Point(b.ActualWidth / 2, b.ActualHeight / 2));
        return GetAncestor(WindowFromPoint(new System.Drawing.Point((int)p.X, (int)p.Y)), 2);
    }

    void Promote()
    {
        // HWND_TOPMOST; SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE
        SetWindowPos(new WindowInteropHelper(this).Handle, new IntPtr(-1), 0, 0, 0, 0, 0x13);
    }

    void RaiseCards()
    {
        if (!IsVisible) return;
        if (!MenuShowing) Promote();
        ticksLeft = 20;
        retries = 2;
        stackTimer.Start();
    }
}
