// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Windows.UI.Notifications.Management;
using Access = Windows.UI.Notifications.Management.UserNotificationListenerAccessStatus;

partial class ToastFlow
{
    Guide guide;
    void ShowGuide(bool replay)
    {
        if (guide == null)
        {
            paletteTimer.Start();
            guide = new Guide(this);
            guide.Closed += delegate { guide = null; if(!IsVisible) paletteTimer.Stop(); };
            guide.Show();
        }
        guide.WindowState = WindowState.Normal;
        guide.Activate();
        guide.Refresh(replay);
    }

    sealed class Guide : Window
    {
        readonly ToastFlow host;
        readonly Canvas scene = new Canvas { Width=392, Height=218, ClipToBounds=true };
        readonly TextBlock title = Label("",22), detail = Label("",14), step = Label("",12,"#0067C0");
        readonly Button primary = new Button { Width=164, Height=36, Background=Ink("#0067C0"), Foreground=Brushes.White, BorderThickness=new Thickness(0) };
        readonly Button back = new Button { Width=88, Height=30, Content="← 上一步", Background=Brushes.Transparent, BorderThickness=new Thickness(0) };
        int page, current=-1;
        bool denied, preview, waiting, reviewing, initialized;
        string lastOpened;
        bool? night;
        internal void UpdatePalette()
        {
            bool now=DarkMode();
            if(night==now)return;
            night=now;
            Background=now?Ink("#202020"):Brushes.White;
            title.Foreground=detail.Foreground=back.Foreground=now?Brushes.White:Ink("#172337");
            step.Foreground=now?Ink("#72CBFF"):Ink("#0067C0");
            var body=(StackPanel)Content;
            ((TextBlock)body.Children[4]).Foreground=now?Ink("#C5C9D0"):Ink("#546479");
            ((Border)body.Children[2]).Background=now?Ink("#253142"):Ink("#EEF5FF");
            if(page>=0)Paint(page,preview,denied);
        }
        static TextBlock Label(string text,double size,string color="#172337")
        {
            return new TextBlock { Text=text, FontSize=size, Foreground=Ink(color), TextWrapping=TextWrapping.Wrap };
        }
        public Guide(ToastFlow owner)
        {
            host=owner;
            Title="ToastFlow · 通知授权引导";
            WindowStartupLocation=WindowStartupLocation.CenterScreen;
            ResizeMode=ResizeMode.NoResize;
            SizeToContent=SizeToContent.WidthAndHeight;
            Background=Brushes.White;
            FontFamily=new FontFamily("Microsoft YaHei UI");
            var body=new StackPanel {Width=392,Margin=new Thickness(24)};
            Content=body;
            var header=new DockPanel();
            DockPanel.SetDock(back,Dock.Right);
            header.Children.Add(back);
            step.VerticalAlignment=VerticalAlignment.Center;
            header.Children.Add(step);
            body.Children.Add(header);
            back.Click+=delegate { Previous(); };
            title.FontWeight=FontWeights.SemiBold;
            title.Margin=new Thickness(0,5,0,14);
            body.Children.Add(title);
            body.Children.Add(new Border {Background=Ink("#EEF5FF"), CornerRadius=new CornerRadius(12), Child=scene});
            detail.Margin=new Thickness(0,14,0,8);
            detail.MinHeight=48;
            body.Children.Add(detail);
            body.Children.Add(Label("仅在请勿打扰开启时展示新通知。最多在内存中保留 30 张卡片，不删除系统通知。未识别的优先应用可设为「仅由 Windows 提醒」。",12,"#546479"));
            var buttons=new StackPanel { Orientation=Orientation.Horizontal, HorizontalAlignment=HorizontalAlignment.Right, Margin=new Thickness(0,18,0,0) };
            var later=new Button { Content="关闭",Width=94,Height=36,Margin=new Thickness(0,0,12,0) };
            later.Click+=delegate { Close(); };
            primary.Click+=delegate { Advance(); };
            buttons.Children.Add(later); buttons.Children.Add(primary);
            body.Children.Add(buttons);
            Activated+=delegate { if (initialized && !waiting && !preview && !reviewing) Refresh(false); };
            Closed+=delegate { scene.Children.Clear(); };
            UpdatePalette();
        }
        internal static int Needed(Access access,bool quiet)
        {
            return access!=Access.Allowed ? 0 : quiet ? 2 : 1;
        }
        internal static string Settings(int n,bool blocked)
        {
            return n==1 ? "ms-settings:notifications" :
                n==0 && blocked ? "ms-settings:privacy-notifications" : null;
        }
        internal void Previous()
        {
            if (waiting || page<=0) return;
            reviewing=!preview;
            Paint(page-1,preview,false);
        }
        internal void NextReview()
        {
            if (!preview && page+1>=current) { reviewing=false; Refresh(false); }
            else Paint(page+1,preview,false);
        }
        void OpenSettings(string uri)
        {
            try { System.Diagnostics.Process.Start(uri); }
            catch { detail.Text="请按 Win + I，进入"+(page==1?"「系统 → 通知」开启请勿打扰。":"「隐私和安全性 → 通知」允许访问通知。"); }
        }
        internal string TakeTarget(int n,bool blocked)
        {
            string uri=Settings(n,blocked);
            if(uri==lastOpened) return null;
            lastOpened=uri;
            return uri;
        }
        public void Refresh(bool replay)
        {
            if (waiting || host.testing) return;
            initialized=true;
            reviewing=false;
            if (replay) { Paint(0,true,false); return; }
            try
            {
                var access=UserNotificationListener.Current.GetAccessStatus();
                current=Needed(access,access==Access.Allowed && host.Dnd());
                Paint(current,false,access==Access.Denied);
                string uri=TakeTarget(page,denied);
                // Never reopen the same Settings page merely because focus returned.
                if(uri!=null) Dispatcher.BeginInvoke(new Action(delegate {
                    if(IsVisible && !preview && !reviewing && uri==Settings(page,denied))
                        OpenSettings(uri);
                }));
            }
            catch(Exception ex) { Failure(ex); }
        }
        void Failure(Exception ex)
        {
            Paint(0,false,true);
            title.Text="暂时无法检查系统状态";
            detail.Text=ex.Message+" 可从托盘运行示例通知。";
            primary.Content="重新检测";
            page=-1;
        }
        async void Advance()
        {
            if (waiting || host.testing) return;
            if (reviewing || preview) { if(page==2) Refresh(false); else NextReview(); return; }
            if (page<0) { Refresh(false); return; }
            try
            {
                if (page==2)
                {
                    Refresh(false);
                    if (page!=2) return;
                    Close();
                    if (!host.live && host.listen.Enabled) await host.Connect();
                    return;
                }
                if (page==1 || denied)
                {
                    OpenSettings(Settings(page,denied));
                    return;
                }
                waiting=true;
                primary.IsEnabled=back.IsEnabled=false;
                await UserNotificationListener.Current.RequestAccessAsync();
                waiting=false;
                if (IsVisible) Refresh(false);
            }
            catch(Exception ex) { if(IsVisible) Failure(ex); }
            finally { waiting=false; primary.IsEnabled=true; back.IsEnabled=page>0; }
        }
        Border Box(double x,double y,double width,double height,string caption,string bg,string color)
        {
            if(night==true) {
                if(bg=="#F3F3F3") bg="#202020";
                else if(bg=="#FFFFFF" && height>15 || bg=="#FCFCFC") bg="#323232";
                else if(bg=="#E5E5E5") bg="#464646";
                if(color=="#192F48") color="#F3F3F3";
            }
            var t=Label(caption,14,color);
            t.HorizontalAlignment=HorizontalAlignment.Center;
            t.VerticalAlignment=VerticalAlignment.Center;
            var b=new Border { Width=width,Height=height,CornerRadius=new CornerRadius(8),Background=Ink(bg),Child=t };
            Put(scene,b,x,y);
            return b;
        }
        static void Animate(DependencyObject obj, DependencyProperty property,double from,double to,double start)
        {
            var a=new DoubleAnimationUsingKeyFrames { Duration=TimeSpan.FromSeconds(3.6),RepeatBehavior=RepeatBehavior.Forever };
            a.KeyFrames.Add(new LinearDoubleKeyFrame(from,TimeSpan.Zero));
            a.KeyFrames.Add(new LinearDoubleKeyFrame(from,TimeSpan.FromSeconds(start)));
            a.KeyFrames.Add(new EasingDoubleKeyFrame(to,TimeSpan.FromSeconds(start+.68)){EasingFunction=new CubicEase {EasingMode=EasingMode.EaseInOut}});
            a.KeyFrames.Add(new LinearDoubleKeyFrame(to,TimeSpan.FromSeconds(3.18)));
            a.KeyFrames.Add(new LinearDoubleKeyFrame(from,TimeSpan.FromSeconds(3.6)));
            var element=obj as UIElement;
            if(element!=null) element.BeginAnimation(property,a); else ((Animatable)obj).BeginAnimation(property,a);
        }
        public void Paint(int n,bool demo,bool blocked)
        {
            page=n; preview=demo; denied=blocked;
            step.Text=(demo?"操作演示":"通知设置")+"    "+(n+1)+" / 3";
            title.Text=n==0?(blocked?"恢复通知访问权限":"允许读取通知"):n==1?"开启「请勿打扰」":"查看堆叠通知";
            detail.Text=n==0?(blocked?"在 Windows 通知访问设置中允许应用访问通知，再回来重新检测。":"点击下方「请求授权」，在 Windows 弹窗中选择「允许」。此步骤不会自动开启接管。"):
                n==1?"按 Win + N 打开通知中心，点击右上角的铃铛，或在通知设置中开启「请勿打扰」。":"鼠标移到卡片上即可展开，移开后收起。右键托盘图标可重新查看引导。";
            if(demo && n==0) detail.Text="实际设置时，点击「请求授权」，再在系统弹窗中点「允许」。这里仅为演示，不会修改权限。";
            primary.Content=demo?(n==2?"查看当前状态":"下一步"):n==0?(blocked?"打开权限设置":"请求授权"):n==1?"打开通知设置":host.live?"完成":"开启接管";
            back.Visibility=n>0?Visibility.Visible:Visibility.Hidden;
            back.IsEnabled=n>0;
            if(reviewing)
            {
                primary.Content="下一步";
                if(n==0) detail.Text="通知访问已获允许。此处仅回看授权步骤，不会再次请求权限。";
            }
            if(n==1 && !demo && !reviewing) detail.Text="在「系统 → 通知」中打开「请勿打扰」，然后回到这里。ToastFlow 会自动检测。";
            if(blocked) detail.Text="在「隐私和安全性 → 通知」中允许应用访问通知，再回到这里自动检测。";
            scene.Children.Clear();
            Put(scene,Label("示意动画",11,"#526781"),14,7);
            const string blue="#0067C0", white="#FFFFFF", ink="#192F48";
            bool motion=SystemParameters.ClientAreaAnimation;
            if(n==2)
            {
                var backCard=Box(58,54,276,54,"日历     ·     会议即将开始",white,ink);
                if(motion) Animate(backCard,Canvas.TopProperty,103,54,1);
                Box(50,115,292,60,"邮件     ·     收到一封新邮件",white,ink);
            }
            else
            {
                if(n==0&&!blocked)
                {
                    Box(30,32,332,164,"","#F3F3F3",ink);
                    Box(30,32,332,103,"",white,ink);
                    var question=Label("是否允许 ToastFlow 访问你的通知？",16);
                    question.FontWeight=FontWeights.SemiBold;
                    Put(scene,question,48,53);
                    Put(scene,Label("此应用将能够读取你的通知。",12,"#555555"),48,91);
                    Box(46,148,145,33,"允许",blue,white);
                    Box(201,148,145,33,"不允许",white,ink);
                }
                else
                {
                    Box(10,24,372,186,"","#F3F3F3",ink);
                    Put(scene,Label("←    设置",10),20,31);
                    Put(scene,Label("─      □      ×",10),304,31);
                    Box(18,55,85,23,"",white,ink);
                    Put(scene,Label("查找设置",10),24,59);
                    Box(18,n==1?86:144,86,25,"","#E5E5E5",ink);
                    Box(18,n==1?91:149,3,15,"",blue,white);
                    Put(scene,Label("系统",11),29,91);
                    Put(scene,Label("蓝牙和设备",11),29,120);
                    Put(scene,Label("隐私和安全性",11),29,149);
                    var path=Label(n==1?"系统   >   通知":"隐私和安全性   >   通知",14);
                    path.FontWeight=FontWeights.SemiBold;
                    Put(scene,path,116,56);
                    string[] rows=n==1?new[]{"通知","请勿打扰","自动打开「请勿打扰」"}:
                        new[]{"通知访问权限","允许应用访问通知","ToastFlow"};
                    for(int i=0;i<3;i++)
                    {
                        int y=84+i*40;
                        Box(116,y,258,38,"","#FCFCFC",ink);
                        Put(scene,Label(rows[i],12),126,y+10);
                        if(i==2 && n==1) { Put(scene,Label("⌄",12),350,y+8); continue; }
                        Put(scene,Label("开",11),300,y+11);
                        var track=Box(322,y+10,38,18,"",blue,white);
                        track.CornerRadius=new CornerRadius(9);
                        if(i==1)
                        {
                            var off=Box(322,y+10,38,18,"","#808080",white);
                            off.CornerRadius=new CornerRadius(9);
                            var closed=Box(296,y+8,22,22,"关","#FCFCFC",ink);
                            if(motion) { Animate(off,OpacityProperty,1,0,1); Animate(closed,OpacityProperty,1,0,1); }
                            else off.Opacity=closed.Opacity=0;
                        }
                        var knob=Box(345,y+13,12,12,"",white,white);
                        if(i==1 && motion) Animate(knob,Canvas.LeftProperty,325,345,1);
                    }
                }
            }
            if(night==true)
                foreach(UIElement item in scene.Children) {
                    var text=item as TextBlock;
                    if(text!=null)text.Foreground=Brushes.WhiteSmoke;
                }
            var cursor=new System.Windows.Shapes.Path { Data=Geometry.Parse("M0,0 L0,23 6,18 11,28 16,25 11,16 20,16 Z"),Fill=Ink("#12223A"),Stroke=Brushes.White,StrokeThickness=1.5 };
            double x=n==2?292:n==1||blocked?341:135, yClick=n==2?139:n==1||blocked?144:165;
            Put(scene,cursor,x,yClick);
            if(motion)
            {
                Animate(cursor,Canvas.LeftProperty,60,x,.25);
                Animate(cursor,Canvas.TopProperty,184,yClick,.25);
                var pulse=new System.Windows.Shapes.Ellipse {Opacity=0,Width=32,Height=32,Stroke=Ink("#47B8F8"),StrokeThickness=3};
                Put(scene,pulse,x-16,yClick-16);
                var a=new DoubleAnimationUsingKeyFrames {Duration=TimeSpan.FromSeconds(3.6),RepeatBehavior=RepeatBehavior.Forever};
                a.KeyFrames.Add(new LinearDoubleKeyFrame(0,TimeSpan.FromSeconds(.9)));
                a.KeyFrames.Add(new LinearDoubleKeyFrame(1,TimeSpan.FromSeconds(1.05)));
                a.KeyFrames.Add(new LinearDoubleKeyFrame(0,TimeSpan.FromSeconds(1.45)));
                pulse.BeginAnimation(OpacityProperty,a);
            }
        }
    }
}
