// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Runtime.InteropServices;
using System.Windows.Threading;

// The source is our own layered WPF HWND. DWM moves its existing pixels:
// no screen capture, bitmap copies, frame callbacks or extra runtime DLLs.
internal sealed class NativeFlight : IDisposable
{
    // COM vtable order from dcomp.h / dcompanimation.h. For overloaded methods
    // the animation overload comes before the scalar in the Windows ABI.
    [ComImport, Guid("C37EA93A-E7AA-450D-B16F-9746CB0407F3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Device
    {
        void Commit();
        void WaitForCommitCompletion();
        void GetFrameStatistics(out Statistics stats);
        void CreateTargetForHwnd(IntPtr hwnd,int top,out Target target);
        void CreateVisual(out Visual visual);
        void UnusedSurface();
        void UnusedVirtualSurface();
        void UnusedHandle();
        void CreateSurfaceFromHwnd(IntPtr hwnd,out IntPtr content);
        void UnusedTranslate(); void UnusedScale(); void UnusedRotate(); void UnusedSkew();
        void UnusedMatrix(); void UnusedTransformGroup();
        void UnusedTranslate3D(); void UnusedScale3D(); void UnusedRotate3D();
        void UnusedMatrix3D(); void UnusedTransformGroup3D();
        void CreateEffectGroup(out Group group);
        void UnusedRectangleClip();
        void CreateAnimation(out Animation animation);
        void CheckDeviceState(out int ok);
    }
    [ComImport, Guid("eacdd04c-117e-4e17-88f4-d1b12b0e3d89"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Target { void SetRoot(Visual root); }
    [ComImport, Guid("4d93059d-097b-4651-9a60-f0f25116e2f3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Visual
    {
        void AnimateX(Animation path); void SetOffsetX(float x);
        void UnusedAnimateY(); void SetOffsetY(float y);
        void UnusedTransform(); void UnusedMatrix(); void UnusedParent();
        void SetEffect(Group effect);
        void UnusedInterpolation(); void UnusedBorder(); void UnusedClip(); void UnusedRect();
        void SetContent(IntPtr source);
    }
    [ComImport, Guid("A7929A74-E6B2-4bd6-8B95-4040119CA34D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Group { void AnimateOpacity(Animation fade); void SetOpacity(float alpha); }
    [ComImport, Guid("CBFD91D9-51B2-45e4-B3DE-D19CCFB863C5"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Animation
    {
        void Reset();
        void SetAbsoluteBeginTime(long time);
        void AddCubic(double start,float value,float linear,float square,float cube);
        void UnusedSine(); void UnusedRepeat();
        void End(double time,float value);
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Statistics { public long last; public uint numerator,denominator; public long now,frequency,next; }
    [StructLayout(LayoutKind.Sequential)]
    struct Bounds { public int left,top,right,bottom; }
    [DllImport("dcomp.dll",PreserveSig=false)]
    static extern void DCompositionCreateDevice(IntPtr dxgi,ref Guid iid,[MarshalAs(UnmanagedType.Interface)] out Device device);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr w,int key,ref int value,int size);
    [DllImport("user32.dll",CharSet=CharSet.Unicode, SetLastError=true)]
    static extern IntPtr CreateWindowEx(int ex,string cls,string title,int style,int x,int y,int w,int h,
        IntPtr parent,IntPtr menu,IntPtr instance,IntPtr param);
    [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr w);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr w,int command);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr w,out Bounds b);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr w,IntPtr after,int x,int y,int width,int height,int flags);
    const int CloakAttribute=13, Transparent=0x20, ToolWindow=0x80, NoActivate=0x08000000,
        NoRedirectionBitmap=0x00200000, Layered=0x80000, Popup=unchecked((int)0x80000000);
    readonly DispatcherTimer finish=new DispatcherTimer();
    readonly IntPtr source;
    IntPtr host;
    Device device;
    Target target;
    Group group;
    Visual visual;
    bool cloaked;
    System.Drawing.Rectangle contact;
    internal bool Touches(System.Drawing.Point p) { return cloaked && contact.Contains(p); }
    internal bool Exiting { get { return cloaked && done!=null; } }
    Action done;
    internal bool Active { get { return cloaked; } }
    internal NativeFlight(IntPtr hwnd)
    {
        source=hwnd;
        finish.Tick+=delegate {
            var callback=done;
            finish.Stop();
            if(callback!=null)callback();
            else Cancel();
        };
    }
    internal void Prepare()
    {
        host=CreateWindowEx(NoActivate|ToolWindow|NoRedirectionBitmap|Transparent|Layered,
            "Static","",Popup,0,0,1,1,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
        if(host==IntPtr.Zero)throw new System.ComponentModel.Win32Exception();
        var iid=typeof(Device).GUID;
        DCompositionCreateDevice(IntPtr.Zero,ref iid,out device);
        device.CreateTargetForHwnd(host,1,out target);
        device.CreateVisual(out visual);
        device.CreateEffectGroup(out group);
        visual.SetEffect(group);
        IntPtr content;
        device.CreateSurfaceFromHwnd(source,out content);
        try { visual.SetContent(content); } finally { Marshal.Release(content); }
        target.SetRoot(visual);
        // Compile the native animation path while idle. The host is still hidden.
        Tween(false,false,1,0);
        group.SetOpacity(0);
        device.Commit();
    }
    void Tween(bool opacity,bool leaving,float distance,double delay)
    {
        Animation a;
        device.CreateAnimation(out a);
        try
        {
            double seconds=opacity ? (leaving ? .105 : .085) : (leaving ? .165 : .300);
            float rate=(float)(1/seconds);
            float start=leaving?0:distance;
            if(opacity)start=leaving?1:0;
            if(delay>0)a.AddCubic(0,start,0,0,0);
            if(opacity)
                a.AddCubic(delay,start,leaving?-rate:rate,0,0);
            else if(leaving)
                a.AddCubic(delay,0,0,.6f*distance*rate*rate,.4f*distance*rate*rate*rate);
            else
                a.AddCubic(delay,start,-2.3f*distance*rate,1.72f*distance*rate*rate,-.42f*distance*rate*rate*rate);
            a.End(delay+seconds,opacity?(leaving?0:1):(leaving?distance:0));
            if(opacity)group.AnimateOpacity(a);else visual.AnimateX(a);
        }
        finally { Marshal.ReleaseComObject(a); }
    }
    internal void Play(bool leaving,double logicalHeight,double cardHeight,Action onExit)
    {
        Bounds b;
        if(!GetWindowRect(source,out b)||logicalHeight<=0)throw new InvalidOperationException("window bounds");
        int width=b.right-b.left,height=b.bottom-b.top;
        // Keep the transient surface to one card plus rims and shadow.
        int crop=Math.Min(height,(int)Math.Ceiling((cardHeight+36)*height/logicalHeight));
        int margin=(int)Math.Round(width*12.0/388);
        contact=System.Drawing.Rectangle.FromLTRB(b.left+margin,b.bottom-crop+margin,b.right-margin,b.bottom-margin);
        if(width<=0||crop<=0)throw new InvalidOperationException("empty surface");
        Statistics stats;
        device.GetFrameStatistics(out stats);
        double frame=stats.numerator>0? Math.Min(.034,(double)stats.denominator/stats.numerator):.016;
        // Leave enough lead time for WPF to supply the first frame before moving it.
        double delay=leaving?0:Math.Max(.025,frame*2);
        visual.SetOffsetY(crop-height);
        Tween(false,leaving,width,delay);
        Tween(true,leaving,1,leaving ? .060 : delay);
        device.Commit();
        int on=1;
        Marshal.ThrowExceptionForHR(DwmSetWindowAttribute(source,CloakAttribute,ref on,4));
        cloaked=true;
        const int showNoActivate=0x40|0x10;
        if(!SetWindowPos(host,new IntPtr(-1),b.left,b.bottom-crop,width,crop,showNoActivate))
            throw new InvalidOperationException("composition host");
        done=onExit;
        finish.Interval=TimeSpan.FromSeconds(delay+(leaving ? .165 : .300)+Math.Max(.020,frame*2));
        finish.Start();
    }
    internal void Cancel()
    {
        finish.Stop();
        done=null;
        if(!cloaked)return;
        int off=0;
        // Handoff to the real WPF window with its normal hit testing.
        DwmSetWindowAttribute(source,CloakAttribute,ref off,4);
        ShowWindow(host,0);
        cloaked=false;
    }
    public void Dispose()
    {
        Cancel();
        if(target!=null)Marshal.ReleaseComObject(target);
        if(visual!=null)Marshal.ReleaseComObject(visual);
        if(group!=null)Marshal.ReleaseComObject(group);
        if(device!=null)Marshal.ReleaseComObject(device);
        if(host!=IntPtr.Zero)DestroyWindow(host);
        target=null;visual=null;group=null;device=null;host=IntPtr.Zero;
    }
}
