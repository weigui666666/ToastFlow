// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Windows;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
partial class ToastFlow
{
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    internal async Task TestStack()
    {
        var before = GetForegroundWindow();
        Demo();
        await Task.Delay(400);
        var me = new WindowInteropHelper(this).Handle;
        var point = layers[0].PointToScreen(new Point(182, 50));
        var cover = new Window { Width=210, Height=85, ShowActivated=false,
            ShowInTaskbar=false, WindowStyle=WindowStyle.None, ResizeMode=ResizeMode.NoResize,
            Background=System.Windows.Media.Brushes.SlateGray };
        var h = new WindowInteropHelper(cover).EnsureHandle();
        SetWindowPos(h, IntPtr.Zero, (int)point.X-90, (int)point.Y-40, 180, 80, 0x14);
        cover.Show();
        await Task.Delay(150);
        if (AtCard(0)!=me) throw new Exception("ordinary window");
        Action overlap = () => {
            SetWindowPos(h, new IntPtr(-1),0,0,0,0,0x13);
            if (AtCard(0)!=h) throw new Exception("cover did not overlap");
        };
        overlap();
        await Task.Delay(550);
        if (AtCard(0)!=me) throw new Exception("automatic recovery");
        overlap();
        Open();
        if (AtCard(0)!=me) throw new Exception("reopen");
        if (GetForegroundWindow()!=before || before==me) throw new Exception("foreground changed");
        cover.Close();
        Hide();
        if (stackTimer.IsEnabled) throw new Exception("timer still running");
        Console.WriteLine("PASS ordinary, topmost overlap, recovery, reopen, foreground, timer stop");
    }
}
class StackingTests
{
    [STAThread] static int Main()
    {
        var app = new Application {ShutdownMode=ShutdownMode.OnExplicitShutdown};
        app.Startup += async (s,e) => {
            try { await new ToastFlow(true).TestStack(); app.Shutdown(0); }
            catch(Exception ex) { Console.Error.WriteLine(ex); app.Shutdown(1); }
        };
        return app.Run();
    }
}
