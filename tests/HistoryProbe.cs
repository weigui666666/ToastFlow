// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Linq;
using System.Threading;
using Windows.UI.Notifications;
using Windows.Data.Xml.Dom;

class HistoryProbe
{
    static ToastNotification[] OnlyTest(string app,string group)
    {
        return ToastNotificationManager.History.GetHistory(app).Where(n=>n.Group==group &&
            (n.Tag=="protocol"||n.Tag=="reply")).ToArray();
    }
    static string[] Visible(ToastNotification item)
    {
        return item.Content.SelectNodes("/toast/visual/binding/text").Select(x=>x.InnerText).ToArray();
    }
    // Input is already restricted to the test group. No tag, group, action or
    // synthetic key is used to decide which message matches the displayed text.
    static ToastNotification Unique(ToastNotification[] items,string[] lines)
    {
        var matches=items.Where(x=>Visible(x).SequenceEqual(lines,StringComparer.Ordinal)).Take(2).ToArray();
        return matches.Length==1?matches[0]:null;
    }
    [MTAThread] static int Main(string[] args)
    {
        if(args.Length!=3 || !System.Text.RegularExpressions.Regex.IsMatch(args[2],"^tf[0-9a-f]{14}$"))return 1;
        string app=args[1], group=args[2], link="toastflow-test://chat/"+group;
        try
        {
            if(args[0]=="clean")
            {
                foreach(var kind in new[]{"protocol","reply"})ToastNotificationManager.History.Remove(kind,group,app);
                Thread.Sleep(350);
                int count=OnlyTest(app,group).Length;
                Console.WriteLine("remaining test notifications="+count);
                return count==0?0:3;
            }
            if(args[0]=="send")
            {
                var sender=ToastNotificationManager.CreateToastNotifier(app);
                foreach(var kind in new[]{"protocol","reply"})
                {
                    var doc=new XmlDocument();
                    string start=kind=="protocol"?"activationType='protocol' launch='"+link+"'":"launch='thread="+group+"'";
                    string actions=kind=="protocol"?"<action activationType='protocol' content='View' arguments='"+link+"'/>":
                        "<input id='answer' type='text' placeHolderContent='Test'/><action content='Send' activationType='foreground' arguments='reply="+group+"' hint-inputId='answer'/>";
                    doc.LoadXml("<toast "+start+"><visual><binding template='ToastGeneric'><text>"+group+"</text><text>same content</text></binding></visual><actions>"+actions+"</actions><audio silent='true'/></toast>");
                    sender.Show(new ToastNotification(doc){SuppressPopup=true,Group=group,Tag=kind,ExpirationTime=DateTimeOffset.Now.AddSeconds(60)});
                    Thread.Sleep(400);
                }
                Console.WriteLine("sender pid="+System.Diagnostics.Process.GetCurrentProcess().Id);
                return 0;
            }
            if(args[0]!="read")return 1;
            Console.WriteLine("reader pid="+System.Diagnostics.Process.GetCurrentProcess().Id);
            var history=OnlyTest(app,group);
            Console.WriteLine("matching test items="+history.Length);
            if(history.Length!=2 || history.Select(x=>x.Tag).Distinct().Count()!=2)return 4;
            var lines=new[]{group,"same content"};
            var collision=Unique(history,lines)==null && history.All(n=>Visible(n).SequenceEqual(lines));
            var single=history.All(n=>Unique(new[]{n},lines)==n);
            var absent=Unique(history,new[]{group,"no such text"})==null;
            Console.WriteLine("duplicateRejected={0} uniqueMatched={1} missingRejected={2}",collision,single,absent);
            if(!collision || !single || !absent)return 8;
            if(DirectRoute.Select(history.Select(x=>x.Content),lines)!=null)return 12;
            foreach(var n in history)
            {
                var item=DirectRoute.Select(new[]{n.Content},lines);
                if(item==null || (n.Tag=="protocol" ? item.Destination==null || item.Destination.OriginalString!=link :
                    !item.Reply || item.Destination!=null))return 13;
            }
            var pdoc=history.Single(n=>n.Tag=="protocol").Content;
            var original=DirectRoute.Select(new[]{pdoc},lines);
            if(!DirectRoute.Unchanged(original,DirectRoute.Select(new[]{pdoc},lines)))return 14;
            pdoc.DocumentElement.SetAttribute("launch",link+"-changed");
            if(DirectRoute.Unchanged(original,DirectRoute.Select(new[]{pdoc},lines)))return 15;
            pdoc.DocumentElement.SetAttribute("launch",link);
            Console.WriteLine("PASS recheck rejects changed destination");
            Console.WriteLine("PASS integrated policy on isolated test group: protocol, reply, ambiguity");
            int passed=0;
            foreach(var toast in history)
            {
                var doc=toast.Content;
                if(doc.SelectSingleNode("/toast/visual/binding/text").InnerText!=group)return 5;
                bool protocol=toast.Tag=="protocol";
                var root=doc.DocumentElement;
                var btn=(XmlElement)doc.SelectSingleNode("/toast/actions/action");
                var input=(XmlElement)doc.SelectSingleNode("/toast/actions/input");
                bool launch=root.GetAttribute("launch")== (protocol?link:"thread="+group);
                bool argsOk=btn!=null && btn.GetAttribute("arguments")== (protocol?link:"reply="+group);
                bool mode=protocol?root.GetAttribute("activationType")=="protocol":(String.IsNullOrEmpty(root.GetAttribute("activationType"))||root.GetAttribute("activationType")=="foreground");
                bool field=protocol?input==null:input!=null&&input.GetAttribute("type")=="text"&&input.GetAttribute("id")=="answer"&&btn!=null&&btn.GetAttribute("hint-inputId")=="answer";
                Console.WriteLine("{0}: launch={1} action={2} mode={3} inputShape={4}",toast.Tag,launch,argsOk,mode,field);
                if(launch&&argsOk&&mode&&field)passed++;
            }
            return passed==2?0:6;
        }
        catch(Exception e){Console.Error.WriteLine(e.GetType().Name+" "+e.HResult.ToString("X"));return 7;}
    }
}
