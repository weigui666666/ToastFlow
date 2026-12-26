// SPDX-License-Identifier: GPL-3.0-only
// Optional desktop integration test. Uses only synthetic cards, never the notification listener.
using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;

partial class ToastFlow
{
    [DllImport("dwmapi.dll")]
    static extern int DwmGetWindowAttribute(IntPtr hwnd,int attribute,out int value,int size);
    void CheckHandoff(string label)
    {
        int flag;
        var window=new WindowInteropHelper(this).Handle;
        if(!IsVisible || !deck.IsHitTestVisible || flight.X!=0 || (compositor!=null && compositor.Active) ||
            DwmGetWindowAttribute(window,14,out flag,4)!=0 || flag!=0 || AtCard(0)!=window)
            throw new Exception("Handoff failed: "+label);
    }

    internal async Task CheckFlight()
    {
        testing=false;
        follow=false;
        WarmCards();
        notes.Add(new Note("ToastFlow","模拟通知","动画测试",""));
        await Task.Delay(150);
        bool native=SystemParameters.ClientAreaAnimation && !SystemParameters.IsRemoteSession;
        Open();
        if(native && (compositor==null || !compositor.Active))
            throw new Exception("Native entrance unavailable. Move pointer away from the card and retry.");
        await Task.Delay(520);
        CheckHandoff("entry");
        if(native)
        {
            Fly(true);
            if(!compositor.Exiting)throw new Exception("No exit animation");
            await Task.Delay(65);
            Open();
            await Task.Delay(480);
            CheckHandoff("interrupted exit");
            Dismiss();
            Open();
            await Task.Delay(45);
            Expand(true);
            if(!expanded || hide.IsEnabled || compositor.Active)throw new Exception("Hover did not settle");
            Expand(false);
            if(!hide.IsEnabled)throw new Exception("Timeout did not resume");
            Fly(true);
            await Task.Delay(400);
            if(compositor.Active || IsVisible)throw new Exception("Stuck exit");
            Open();
            await Task.Delay(40);
            SetAlt(true);
            if(!single || !expanded || compositor.Active)throw new Exception("Modifier did not settle");
            SetAlt(false);
            Dismiss();
            Open();
            Clear();
            await Task.Delay(450);
            if(compositor.Active || IsVisible || notes.Count!=0)throw new Exception("Clear failed");
            Console.WriteLine("PASS native entrance, interruption, hover, exit, modifier and clear");
        }
        else Console.WriteLine("SKIP native motion: remote session or system animations off");
        Clear();
        ReleaseFlight(null);
        useWpf=true;
        notes.Add(new Note("ToastFlow","模拟通知","兼容模式测试",""));
        Open();
        await Task.Delay(450);
        CheckHandoff("WPF");
        Fly(true);
        await Task.Delay(360);
        if(IsVisible)throw new Exception("Fallback exit");
        Console.WriteLine("PASS WPF fallback");
    }
}
class FlightTests
{
    [STAThread] static int Main()
    {
        var app=new Application {ShutdownMode=ShutdownMode.OnExplicitShutdown};
        app.Startup+=async delegate {
            try {await new ToastFlow(true).CheckFlight();app.Shutdown(0);}
            catch(Exception ex){Console.Error.WriteLine(ex);app.Shutdown(1);}
        };
        return app.Run();
    }
}
