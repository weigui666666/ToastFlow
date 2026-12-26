// SPDX-License-Identifier: GPL-3.0-only
using System;
using Access = Windows.UI.Notifications.Management.UserNotificationListenerAccessStatus;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
partial class ToastFlow {
    internal int CheckEdges() {
        canvasHeight=820; int fails=0,count=0;
        string[] bodies={"","Short","First line\nSecond line"};
        foreach(string a in bodies)foreach(string b in bodies)foreach(string c in bodies) {
            notes.Clear();pos=0;
            foreach(string body in new[]{a,b,c}) notes.Add(new Note("Demo","Synthetic",body,""));
            Draw(1);
            for(int state=0;state<3;state++){
                if(state==1){Expand(true);Expand(false);}
                if(state==2){SetAlt(true);SetAlt(false);}
                count++;
                var edges=deck.Children.OfType<Border>().Where(x=>!layers.Contains(x)&&x.Visibility==Visibility.Visible).OrderByDescending(x=>Canvas.GetTop(x)).ToList();
                bool ok=shown==3 && layers[0].Visibility==Visibility.Visible && layers.Skip(1).All(x=>x.Visibility==Visibility.Collapsed) && edges.Count==2;
                for(int i=0;i<edges.Count;i++)
                    ok &= edges[i].Child==null && edges[i].Height==6 && Math.Abs(Canvas.GetTop(edges[i])-(BottomEdge-layers[0].Height-6*(i+1)))<.01;
                if(!ok) fails++;
            }
        }
        for(int n=0;n<3;n++){
            notes.Clear();
            for(int i=0;i<n;i++)notes.Add(new Note("Demo","A","Short",""));
            Draw(0);count++;
            if(deck.Children.OfType<Border>().Count(x=>!layers.Contains(x)&&x.Visibility==Visibility.Visible)!=Math.Max(0,n-1))fails++;
        }
        Console.WriteLine("Edge checks: {0} cases, {1} failures",count,fails);
#if GUIDE
        var g=new Guide(this);
        for(int i=0;i<4;i++){
            g.Paint(i%3,i!=3,i==3);
            var root=(StackPanel)g.Content;root.Background=Brushes.White;
            root.Measure(new Size(460,600));root.Arrange(new Rect(root.DesiredSize));root.UpdateLayout();
            var scene=(Canvas)((Border)root.Children[2]).Child;
            var pointer=scene.Children.OfType<System.Windows.Shapes.Path>().Single();
            if(SystemParameters.ClientAreaAnimation && !pointer.HasAnimatedProperties) fails++;
            if(root.DesiredSize.Height>550 || scene.ActualWidth!=392) fails++;
            var image=new System.Windows.Media.Imaging.RenderTargetBitmap(440,500,96,96,PixelFormats.Pbgra32);
            image.Render(root);
            var png=new System.Windows.Media.Imaging.PngBitmapEncoder();
            png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
            using(var stream=System.IO.File.Create("bin/guide-test-"+i+".png"))png.Save(stream);
        }
        foreach(var access in new[]{Access.Unspecified,Access.Denied,Access.Allowed})
        foreach(bool quiet in new[]{false,true}) {
            int n=Guide.Needed(access,quiet);
            if(n!=(access==Access.Allowed?(quiet?2:1):0)) fails++;
            var uri=g.TakeTarget(n,access==Access.Denied);
            if(quiet && access==Access.Denied) { if(uri!=null) fails++; }
            else if(uri!=(access==Access.Denied?"ms-settings:privacy-notifications":n==1?"ms-settings:notifications":null)) fails++;
            if(g.TakeTarget(n,access==Access.Denied)!=null) fails++;
        }
        g.Paint(2,true,false);
        var panel=(StackPanel)g.Content;
        var button=(Button)((StackPanel)panel.Children[panel.Children.Count-1]).Children[1];
        var previous=(Button)((DockPanel)panel.Children[0]).Children[0];
        g.Previous();g.Previous();
        if(previous.Visibility==Visibility.Visible || (string)button.Content!="下一步") fails++;
        g.NextReview();g.NextReview();
        if(previous.Visibility!=Visibility.Visible || (string)button.Content!="查看当前状态") fails++;
        Console.WriteLine("Guide routing: 6 states, repeat focus and back/next; failures={0}",fails);
        g.Close();
        Console.WriteLine("Guide: 4 scenes; motion={0}; total failures={1}",SystemParameters.ClientAreaAnimation,fails);
#endif
        return fails==0?0:1;
    }
}
class EdgeTests {
    [STAThread] static int Main(){
        var app=new Application {ShutdownMode=ShutdownMode.OnExplicitShutdown};
        var w=new ToastFlow(true);int result=w.CheckEdges();app.Shutdown();return result;
    }
}
