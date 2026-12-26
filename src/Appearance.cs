// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using F=System.Windows.Forms;
using D=System.Drawing;

partial class ToastFlow
{
    readonly TranslateTransform flight=new TranslateTransform();
    int flightId;
    static bool DarkMode()
    {
        try { return !SystemParameters.HighContrast && Convert.ToInt32(Microsoft.Win32.Registry.GetValue(
            @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1))==0; }
        catch { return false; }
    }
    NativeFlight compositor;
    bool useWpf;
    void PrepareFlight()
    {
        if(useWpf || compositor!=null || testing || !SystemParameters.ClientAreaAnimation ||
            SystemParameters.IsRemoteSession) return;
        try
        {
            compositor=new NativeFlight(new System.Windows.Interop.WindowInteropHelper(this).EnsureHandle());
            compositor.Prepare();
        }
        catch(Exception ex){ ReleaseFlight(ex); }
    }
    void ReleaseFlight(Exception error)
    {
        if(compositor!=null)compositor.Dispose();
        compositor=null;
        if(error!=null)
        {
            useWpf=true;
            System.Diagnostics.Debug.WriteLine(error);
#if TIMING
            Console.WriteLine(error);
#endif
        }
    }
    void SettleOnInput()
    {
        // Reuse the existing key timer, not a per-frame managed animation.
        if(compositor==null || !compositor.Active || compositor.Exiting)return;
        if(compositor.Touches(F.Cursor.Position))compositor.Cancel();
    }
    void ResetFlight()
    {
        flightId++;
        if(compositor!=null)compositor.Cancel();
        flight.BeginAnimation(TranslateTransform.XProperty,null);
        layers[0].BeginAnimation(OpacityProperty,null);
        deck.IsHitTestVisible=true;
    }
    void Fly(bool leaving)
    {
        // A burst updates the existing visual instead of hiding and restarting it.
        if(!leaving && IsVisible && compositor!=null && compositor.Active)
        {
            if(compositor.Exiting) ResetFlight();
            return;
        }
        double start=flight.X;
        ResetFlight();
        if(testing || !SystemParameters.ClientAreaAnimation)
        {
            if(leaving) Dismiss();
            return;
        }
        int id=flightId;
        if(!expanded && !single && !menuOpen)
        {
            PrepareFlight();
            if(compositor!=null)
            {
                try
                {
                    if(leaving)hide.Stop();
                    compositor.Play(leaving,canvasHeight,layers[0].Height,
                        leaving ? (Action)delegate { if(id==flightId)Dismiss(); } : null);
                    return;
                }
                catch(Exception ex){ ReleaseFlight(ex); }
            }
        }
        double distance=Math.Max(388,deck.ActualWidth);
        var duration=TimeSpan.FromMilliseconds(leaving?165:300);
        var path=new DoubleAnimation(leaving?start:distance,leaving?distance:0,duration) {
            EasingFunction=new ExponentialEase {Exponent=leaving?3.0:3.5,EasingMode=leaving?EasingMode.EaseIn:EasingMode.EaseOut}
        };
        if(leaving)
        {
            hide.Stop();
            deck.IsHitTestVisible=false;
            path.Completed+=delegate { if(id==flightId) Dismiss(); };
        }
        else path.FillBehavior=FillBehavior.Stop;
        flight.BeginAnimation(TranslateTransform.XProperty,path);
        layers[0].BeginAnimation(OpacityProperty,new DoubleAnimation(leaving?1:0,leaving?0:1,
            TimeSpan.FromMilliseconds(leaving?105:85)) {
                BeginTime=TimeSpan.FromMilliseconds(leaving?60:0),
                FillBehavior=leaving?FillBehavior.HoldEnd:FillBehavior.Stop });
    }
    sealed class MenuColors:F.ProfessionalColorTable
    {
        static readonly D.Color panel=D.Color.FromArgb(39,39,39),hover=D.Color.FromArgb(61,61,61);
        public override D.Color ToolStripDropDownBackground {get{return panel;}}
        public override D.Color ImageMarginGradientBegin {get{return panel;}}
        public override D.Color ImageMarginGradientMiddle {get{return panel;}}
        public override D.Color ImageMarginGradientEnd {get{return panel;}}
        public override D.Color MenuItemSelected {get{return hover;}}
        public override D.Color MenuItemBorder {get{return hover;}}
        public override D.Color MenuBorder {get{return D.Color.DimGray;}}
        public override D.Color SeparatorDark {get{return D.Color.DimGray;}}
        public override D.Color SeparatorLight {get{return panel;}}
        public override D.Color CheckBackground {get{return hover;}}
        public override D.Color CheckSelectedBackground {get{return hover;}}
    }
    sealed class DarkRenderer:F.ToolStripProfessionalRenderer
    {
        public DarkRenderer():base(new MenuColors()){}
        protected override void OnRenderItemText(F.ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor=e.Item.Enabled?D.Color.WhiteSmoke:D.Color.Silver;
            base.OnRenderItemText(e);
        }
        protected override void OnRenderArrow(F.ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor=D.Color.WhiteSmoke;
            base.OnRenderArrow(e);
        }
    }
    readonly F.ToolStripRenderer nightRenderer=new DarkRenderer();
    void WatchAppearance(F.ContextMenuStrip menu)
    {
        deck.RenderTransform=flight;
        var original=menu.Renderer;
        menu.Opening+=delegate { menu.Renderer=DarkMode()?nightRenderer:original; };
        var timer=new DispatcherTimer {Interval=TimeSpan.FromSeconds(1)};
        timer.Tick+=delegate {
            if(IsVisible && !menuOpen && themeReady && dark!=DarkMode()) Draw(0);
            if(guide!=null) guide.UpdatePalette();
        };
        IsVisibleChanged+=delegate {timer.IsEnabled=IsVisible||guide!=null;};
        timer.IsEnabled=IsVisible;
        paletteTimer=timer;
        Closed+=delegate {timer.Stop(); ReleaseFlight(null);};
    }
    DispatcherTimer paletteTimer;
    static void MenuPalette(ContextMenu menu,bool night)
    {
        if(!night)return;
        menu.Background=Ink("#282828");
        menu.Foreground=Brushes.White;
        menu.BorderBrush=Ink("#505050");
        foreach(object obj in menu.Items)
        {
            var entry=obj as MenuItem;
            if(entry==null)continue;
            entry.Foreground=entry.IsEnabled?Brushes.White:Ink("#AAAAAA");
            entry.MouseEnter+=delegate { entry.Foreground=Brushes.Black; };
            entry.MouseLeave+=delegate { entry.Foreground=Brushes.White; };
        }
    }
}
