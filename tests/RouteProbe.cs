// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Windows.UI.Notifications;
using Windows.Data.Xml.Dom;

[ComVisible(true), Guid("53E31837-6600-4A81-9395-75CFFE746F94"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface INotificationActivationCallback
{
    void Activate([MarshalAs(UnmanagedType.LPWStr)]string id,[MarshalAs(UnmanagedType.LPWStr)]string args,
        [MarshalAs(UnmanagedType.LPArray,SizeParamIndex=3)] Data[] inputs,uint count);
}
[StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
public struct Data
{
    [MarshalAs(UnmanagedType.LPWStr)] public string Key;
    [MarshalAs(UnmanagedType.LPWStr)] public string Value;
}
[ComVisible(true),Guid("60D71532-9EE8-4C42-AC28-78B5D1D2BEE7"),ClassInterface(ClassInterfaceType.None)]
public class LocalFixture:INotificationActivationCallback
{
    public static string Token;
    public static readonly ManualResetEvent Received=new ManualResetEvent(false);
    public void Activate(string id,string args,Data[] inputs,uint count)
    {
        if (id!="ToastFlow.SelfTest" || args!="reply="+Token || count!=1 || inputs==null ||
            inputs.Length!=1 || inputs[0].Key!="answer" || inputs[0].Value!="本地回复 ✓ "+Token)
            throw new ArgumentException("Unmatched fixture");
        Received.Set();
    }
}
class RouteProbe
{
    [DllImport("ole32.dll",ExactSpelling=true)]
    static extern int CoCreateInstance(ref Guid cls,IntPtr outer,uint ctx,ref Guid iid,
        [MarshalAs(UnmanagedType.Interface)] out INotificationActivationCallback receiver);
    static int Serve(string group)
    {
        LocalFixture.Token=group;
        var reg=new RegistrationServices();
        int cookie=reg.RegisterTypeForComClients(typeof(LocalFixture),RegistrationClassContext.LocalServer,RegistrationConnectionType.MultipleUse);
        try
        {
            using(var ready=EventWaitHandle.OpenExisting(group+"ready")) ready.Set();
            return LocalFixture.Received.WaitOne(18000)?0:8;
        }
        finally{reg.UnregisterTypeForComClients(cookie);}
    }
    static int Reply(XmlDocument xml,string group)
    {
        var action=(XmlElement)xml.SelectSingleNode("/toast/actions/action");
        var input=(XmlElement)xml.SelectSingleNode("/toast/actions/input");
        string args=action.GetAttribute("arguments"), key=input.GetAttribute("id");
        if(action.GetAttribute("activationType")!="foreground" || args!="reply="+group ||
           input.GetAttribute("type")!="text" || key!="answer" || action.GetAttribute("hint-inputId")!=key)return 9;
        Guid cls=typeof(LocalFixture).GUID,iid=typeof(INotificationActivationCallback).GUID;
        INotificationActivationCallback endpoint;
        int hr=CoCreateInstance(ref cls,IntPtr.Zero,4,ref iid,out endpoint);
        Console.WriteLine("local COM connect=0x"+hr.ToString("X8"));
        Marshal.ThrowExceptionForHR(hr);
        try{
            var data=new[]{new Data{Key=key,Value="本地回复 ✓ "+group}};
            bool rejected=false;
            try{endpoint.Activate("ToastFlow.SelfTest","reply=wrong-session",data,1);}
            catch(Exception failure){
                if(failure.HResult!=unchecked((int)0x80070057))throw;
                rejected=true;
            }
            Console.WriteLine("Local fixture wrong session rejected="+rejected);
            if(!rejected)return 11;
            endpoint.Activate("ToastFlow.SelfTest",args,data,1);
            return 0;
        }finally{Marshal.ReleaseComObject(endpoint);}
    }
    [MTAThread]static int Main(string[] a)
    {
        try{
            if(a.Length<2 || !System.Text.RegularExpressions.Regex.IsMatch(a[1],"^tf[0-9a-f]{14}$"))return 1;
            var group=a[1];
            var uri=group+"://chat/"+group;
            if(a[0]=="serve")return Serve(group);
            if(a.Length!=3)return 2;
            if(a[0]=="receive"){
                if(a[2]!=uri)return 3;
                using(var signal=EventWaitHandle.OpenExisting(group+"uri"))signal.Set();
                return 0;
            }
            var app=a[2];
            if(a[0]=="send"){
                var sender=ToastNotificationManager.CreateToastNotifier(app);
                foreach(string kind in new[]{"protocol","reply"}){
                    var xml=new XmlDocument();
                    var launch=kind=="protocol"?"activationType='protocol' launch='"+uri+"'":"launch='thread="+group+"'";
                    var action=kind=="protocol"?"":"<actions><input id='answer' type='text'/><action content='Send' activationType='foreground' arguments='reply="+group+"' hint-inputId='answer'/></actions>";
                    xml.LoadXml("<toast "+launch+"><visual><binding template='ToastGeneric'><text>"+group+"</text><text>"+kind+"</text></binding></visual>"+action+"<audio silent='true'/></toast>");
                    sender.Show(new ToastNotification(xml){Tag=kind,Group=group,SuppressPopup=true,ExpirationTime=DateTimeOffset.Now.AddSeconds(60)});
                    Thread.Sleep(350);
                }
                return 0;
            }
            var hist=ToastNotificationManager.History;
            if(a[0]=="clean"){
                foreach(var kind in new[]{"protocol","reply"})hist.Remove(kind,group,app);
                Thread.Sleep(250);
                return hist.GetHistory(app).Any(x=>x.Group==group)?4:0;
            }
            if(a[0]!="protocol" && a[0]!="reply")return 5;
            var test=hist.GetHistory(app).Where(x=>x.Group==group && x.Tag==a[0]).Single();
            var doc=test.Content;
            if(doc.SelectSingleNode("/toast/visual/binding/text").InnerText!=group)return 6;
            if(a[0]=="reply")return Reply(doc,group);
            var link=doc.DocumentElement.GetAttribute("launch");
            if(doc.DocumentElement.GetAttribute("activationType")!="protocol" || link!=uri)return 7;
            Process.Start(new ProcessStartInfo(link){UseShellExecute=true});
            return 0;
        }catch(Exception e){Console.Error.WriteLine(e.GetType().Name+" "+e.HResult.ToString("X8")+" "+e.Message);return 10;}
    }
}
