// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Threading;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using Windows.UI.Notifications;
using Windows.Data.Xml.Dom;
using System.Linq;

partial class ToastFlow
{
    internal static bool ToggleCenterTest()
    {
        return CenterShortcut(k=>(GetAsyncKeyState(k)&0x8000)!=0,
            events=>SendInput((uint)events.Length,events,Marshal.SizeOf(typeof(CenterInput))));
    }
}
class CenterProbe
{
    delegate bool EachWindow(IntPtr h,IntPtr unused);
    [DllImport("user32.dll")] static extern bool EnumWindows(EachWindow fn,IntPtr arg);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out int pid);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,System.Text.StringBuilder s,int n);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h,int attr,out int value,int length);
    static bool Hidden(IntPtr h){
        int cloak;
        return !IsWindowVisible(h) || (DwmGetWindowAttribute(h,14,out cloak,4)==0 && cloak!=0);
    }
    static int ClosedProbe(){
        int shell=0, grids=0, errors=0, hits=0;
        var foreground=GetForegroundWindow();
        IntPtr candidate=IntPtr.Zero;
        AutomationElement target=null;
        EnumWindows((h,arg)=>{
            var cls=new System.Text.StringBuilder(128);
            GetClassName(h,cls,128);
            if(!new[]{"Windows.UI.Core.CoreWindow","XamlExplorerHostIslandWindow","Windows.UI.Composition.DesktopWindowContentBridge"}.Contains(cls.ToString()))return true;
            try{
                int pid;
                GetWindowThreadProcessId(h,out pid);
                using(var proc=System.Diagnostics.Process.GetProcessById(pid)){
                    if(!new[]{"ShellExperienceHost","ShellHost","explorer"}.Contains(proc.ProcessName,StringComparer.OrdinalIgnoreCase))return true;
                }
                shell++;
                var root=AutomationElement.FromHandle(h);
                var grid=root.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.AutomationIdProperty,"NotificationCenterGrid"));
                if(grid==null){
                    var tagged=root.FindAll(TreeScope.Descendants,Match(marker));
                    Console.WriteLine("class="+cls.ToString()+" hidden="+Hidden(h)+" marked="+tagged.Count);
                    return true;
                }
                grids++;
                bool hidden=Hidden(h);
                var titles=grid.FindAll(TreeScope.Descendants,Match(marker));
                var bodies=grid.FindAll(TreeScope.Descendants,Match(marker+"-body"));
                Console.WriteLine("hidden="+hidden+" offscreen="+grid.Current.IsOffscreen+" titles="+titles.Count+" bodies="+bodies.Count);
                if(!hidden || titles.Count!=1 || bodies.Count!=1)return true;
                var el=TreeWalker.RawViewWalker.GetParent(titles[0]);
                if(el.Current.ClassName!="ListViewItem" || !Automation.Compare(el,TreeWalker.RawViewWalker.GetParent(bodies[0])))return true;
                var buttons=el.FindAll(TreeScope.Descendants,new AndCondition(Match(marker+"-send"),new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button)));
                if(buttons.Count==1 && StillSame(grid,el)){hits++;candidate=h;target=buttons[0];}
            }catch(Exception e){errors++;Console.WriteLine(e.GetType().Name);}
            return true;
        },IntPtr.Zero);
        Console.WriteLine("shellWindows="+shell+" grids="+grids+" targets="+hits+" errors="+errors);
        if(grids!=1 || hits!=1 || errors!=0 || !Hidden(candidate) || GetForegroundWindow()!=foreground)return 30;
        object action;
        if(target.Current.Name!=marker+"-send" || !target.Current.IsEnabled || !target.TryGetCurrentPattern(InvokePattern.Pattern,out action))return 31;
        ((InvokePattern)action).Invoke();
        bool ok=activated.WaitOne(3000);
        Console.WriteLine("callback="+ok+" remainedHidden="+Hidden(candidate));
        return ok && Hidden(candidate)?0:32;
    }
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    static readonly string marker="TF"+Guid.NewGuid().ToString("N").Substring(0,14);

    static ManualResetEvent activated=new ManualResetEvent(false);
    static PropertyCondition Match(string exact) {return new PropertyCondition(AutomationElement.NameProperty,exact);}
    static bool StillSame(AutomationElement grid,AutomationElement el)
    {
        return grid.FindAll(TreeScope.Descendants,Match(marker)).Count==1 &&
            grid.FindAll(TreeScope.Descendants,Match(marker+"-body")).Count==1 &&
            el.FindAll(TreeScope.Descendants,Match(marker)).Count==1 &&
            el.FindAll(TreeScope.Descendants,Match(marker+"-body")).Count==1;
    }
    [MTAThread] static int Main(string[] args)
    {
        if(args.Length!=2)return 1;
        bool reply=args[1]=="reply", body=args[1]=="body";
        bool duplicate=args[1]=="duplicate";
        if(args[1]!="closed" && !duplicate && !reply && !body && args[1]!="open" && args[1]!="focus")return 1;
        string app=args[0];
        IntPtr center=IntPtr.Zero;
        try {
            var doc=new XmlDocument();
            doc.LoadXml("<toast launch='"+marker+"'><visual><binding template='ToastGeneric'><text>"+marker+"</text><text>"+marker+"-body</text></binding></visual><actions><input type='text' id='reply' placeHolderContent='"+marker+"-reply'/><action content='"+marker+"-send' arguments='"+marker+"-send' activationType='foreground'/></actions><audio silent='true'/></toast>");
            if(!reply) doc.LoadXml("<toast launch='"+marker+"'><visual><binding template='ToastGeneric'><text>"+marker+"</text><text>"+marker+"-body</text></binding></visual>"+(body?"":"<actions><action content='"+marker+"-send' arguments='"+marker+"-open' activationType='foreground'/></actions>")+"<audio silent='true'/></toast>");
            var notifier=ToastNotificationManager.CreateToastNotifier(app);
            var toast=new ToastNotification(doc){Tag=marker,Group=marker,SuppressPopup=true,ExpirationTime=DateTimeOffset.Now.AddSeconds(55)};
            toast.Activated+=(s,e)=>{var a=e as ToastActivatedEventArgs;if(a==null)return;
                if(reply && a.Arguments==marker+"-send" && a.UserInput.ContainsKey("reply") && (string)a.UserInput["reply"]==marker+"-value")activated.Set();
                if(!reply && a.Arguments==(body?marker:marker+"-open"))activated.Set();};
            try{Console.WriteLine("setting="+notifier.Setting);}catch(Exception ex){ Console.WriteLine(ex.Message); }
            notifier.Show(toast);
            if(duplicate)Thread.Sleep(800);
            if(duplicate)notifier.Show(new ToastNotification(doc){Tag="second",Group=marker,SuppressPopup=true,ExpirationTime=DateTimeOffset.Now.AddSeconds(55)});
            Thread.Sleep(1600);
            bool posted=ToastNotificationManager.History.GetHistory(app).Any(n=>n.Tag==marker && n.Group==marker);
            Console.WriteLine("history="+posted+" matching="+ToastNotificationManager.History.GetHistory(app).Count(n=>n.Group==marker));
            if(!posted) return 2;
            if(args[1]=="closed"){
                int result=ClosedProbe();
                if(result==30){
                    Thread.Sleep(4000);
                    Console.WriteLine("delayed retry");
                    result=ClosedProbe();
                }
                GC.KeepAlive(toast);
                return result;
            }
            IntPtr before=GetForegroundWindow();
            if(!ToastFlow.ToggleCenterTest())return 3;
            Thread.Sleep(duplicate?1550:650);
            IntPtr h=GetForegroundWindow();
            if(h==IntPtr.Zero||h==before)return 4;
            var root=AutomationElement.FromHandle(h);
            Console.WriteLine("root="+root.Current.ClassName);
            if(root.Current.ClassName!="Windows.UI.Core.CoreWindow")return 5;
            var grid=root.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.AutomationIdProperty,"NotificationCenterGrid"));
            if(grid==null)return 5;
            center=h;
            var titles=grid.FindAll(TreeScope.Descendants,Match(marker));
            var bodies=grid.FindAll(TreeScope.Descendants,Match(marker+"-body"));
            Console.WriteLine("titles="+titles.Count+" bodies="+bodies.Count);
            if(duplicate){
                bool rejected=!NativeLookup.Focus("Windows PowerShell",new[]{marker,marker+"-body"},()=>true);
                int expanded=grid.FindAll(TreeScope.Descendants,Match(marker)).Count;
                Console.WriteLine("expandedTitles="+expanded);
                if(expanded!=2)return 24;
                Console.WriteLine("duplicatesRejected="+rejected);
                return rejected?0:25;
            }
            if(titles.Count!=1 || bodies.Count!=1)return 6;
            var el=TreeWalker.RawViewWalker.GetParent(titles[0]);
            if(el.Current.ClassName!="ListViewItem" || !Automation.Compare(el,TreeWalker.RawViewWalker.GetParent(bodies[0])))return 7;
            var group=TreeWalker.RawViewWalker.GetParent(el);
            Console.WriteLine("header="+group.Current.ClassName+" exact="+(group.Current.Name=="Windows PowerShell")+" groupMatches="+group.FindAll(TreeScope.Children,Match("Windows PowerShell")).Count+" gridMatches="+grid.FindAll(TreeScope.Descendants,Match("Windows PowerShell")).Count);
            if(NativeLookup.Focus("Other-"+marker,new[]{marker,marker+"-body"},()=>true))return 21;
            if(NativeLookup.Focus("Windows PowerShell",new[]{marker,marker+"-wrong"},()=>true))return 22;
            bool located=NativeLookup.Focus("Windows PowerShell",new[]{marker,marker+"-body"},()=>true);
            Console.WriteLine("integratedFocus="+located);
            if(!located || args[1]=="focus")return located?0:23;
            if(reply && AutomationElement.FocusedElement.Current.ControlType!=ControlType.Edit)return 26;
            object pat;
            if(center!=GetForegroundWindow() || el.Current.IsOffscreen)return 9;
            if(!body && el.TryGetCurrentPattern(ExpandCollapsePattern.Pattern,out pat)){
                var exp=(ExpandCollapsePattern)pat;
                if(exp.Current.ExpandCollapseState==ExpandCollapseState.Collapsed)exp.Expand();
                Thread.Sleep(550);
            }
            if(center!=GetForegroundWindow() || !StillSame(grid,el))return 10;
            var target=el;
            if(!body){
                var buttons=el.FindAll(TreeScope.Descendants,new AndCondition(Match(marker+"-send"),new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button)));
                if(buttons.Count!=1)return 11;
                target=buttons[0];
                if(reply){
                    var edits=el.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Edit));
                    if(edits.Count!=1||!edits[0].TryGetCurrentPattern(ValuePattern.Pattern,out pat))return 12;
                    var box=(ValuePattern)pat;
                    if(box.Current.IsReadOnly || !String.IsNullOrEmpty(box.Current.Value))return 13;
                    box.SetValue(marker+"-value");
                    Thread.Sleep(300);
                    if(box.Current.Value!=marker+"-value")return 14;
                }
            }
            if(!StillSame(grid,el) || center!=GetForegroundWindow() || target.Current.IsOffscreen ||
                !target.Current.IsEnabled || (!body && target.Current.Name!=marker+"-send") ||
                !target.TryGetCurrentPattern(InvokePattern.Pattern,out pat))return 15;
            ((InvokePattern)pat).Invoke();
            bool ok=activated.WaitOne(3500);
            Console.WriteLine("mode="+args[1]+" callbackVerified="+ok);
            GC.KeepAlive(toast);
            return ok?0:16;
        } catch(Exception e){Console.WriteLine(e.ToString());return 8;}
        finally {
            if(center!=IntPtr.Zero && center==GetForegroundWindow())ToastFlow.ToggleCenterTest();
            try{ToastNotificationManager.History.Remove(marker,marker,app);
                if(duplicate)ToastNotificationManager.History.Remove("second",marker,app);
                Thread.Sleep(200);
                Console.WriteLine("cleaned="+!ToastNotificationManager.History.GetHistory(app).Any(n=>n.Group==marker));}catch(Exception e){Console.WriteLine(e.Message);}
        }
    }
}
