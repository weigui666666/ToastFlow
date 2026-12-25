// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using Windows.UI.Notifications;

partial class ToastFlow
{
    bool routeBusy;
    bool SameSource(Note n,int token)
    {
        if(!live || paused || epoch!=token || !notes.Contains(n) || !ValidApp(n.id) ||
           notes.Any(other=>other!=n && String.Equals(other.id,n.id,StringComparison.OrdinalIgnoreCase)
               && other.title==n.title && other.body==n.body))return false;
        var current=listener.GetNotification(n.systemId);
        if(current==null || current.CreationTime.UtcDateTime.Ticks!=n.createdTicks ||
           !String.Equals(current.AppInfo.AppUserModelId,n.id,StringComparison.OrdinalIgnoreCase))return false;
        var binding=current.Notification.Visual.GetBinding(KnownNotificationBindings.ToastGeneric);
        return binding!=null && binding.GetTextElements().Select(x=>x.Text)
            .Where(x=>!String.IsNullOrWhiteSpace(x)).SequenceEqual(n.originalLines,StringComparer.Ordinal);
    }

    void OfferCenter(Note n,string reason)
    {
        if(!live || !notes.Contains(n))return;
        if(MessageBox.Show(reason+"\n\n是否改为打开系统通知中心，尝试定位原通知？","ToastFlow",MessageBoxButton.YesNo,
            MessageBoxImage.Information,MessageBoxResult.No)==MessageBoxResult.Yes)QueueCenter(n);
    }

    static async Task<bool> ConfirmHandler(string id,string family,DirectRoute.Candidate route)
    {
        var apps=await Windows.System.Launcher.FindUriSchemeHandlersAsync(route.Destination.Scheme);
        return DirectRoute.Owned(id,family,route.Target,apps.Select(a=>a.AppUserModelId).ToArray());
    }

    async void TryDirect(Note n)
    {
        if(testing || routeBusy || !live || !notes.Contains(n))return;
        int token=epoch;
        routeBusy=true;
        try
        {
            if(n.originalLines==null || !SameSource(n,token))
            {OfferCenter(n,"原通知已变更、失效或有重复项。");return;}
            var item=await Task.Run(()=>DirectRoute.Read(n.id,n.originalLines));
            if(token!=epoch || !notes.Contains(n))return;
            if(item==null){OfferCenter(n,"未找到唯一匹配的原通知。");return;}
            if(item.Destination==null)
            {
                OfferCenter(n,item.Reply?"检测到回复框，请在系统原通知中回复。":"这条通知没有可核对的应用直达链接。");
                return;
            }
            int bang=n.id.IndexOf('!');
            if(bang<=0){OfferCenter(n,"无法核对这个桌面应用的协议归属。");return;}
            if(!SameSource(n,token))return;
            string family=listener.GetNotification(n.systemId).AppInfo.Package.Id.FamilyName;
            bool owned=await ConfirmHandler(n.id,family,item);
            if(token!=epoch || !notes.Contains(n))return;
            if(!owned)
            {OfferCenter(n,"目标应用与来源不一致，或无法唯一确认。");return;}
            if(MessageBox.Show("请求交给 "+n.app+" 打开以下链接？\n\n"+item.Destination.AbsoluteUri+
                "\n\n请核对地址及操作。取消不会打开链接。","ToastFlow · 确认直达",
                MessageBoxButton.OKCancel,MessageBoxImage.Question,MessageBoxResult.Cancel)!=MessageBoxResult.OK)return;
            var check=await Task.Run(()=>DirectRoute.Read(n.id,n.originalLines));
            if(!SameSource(n,token))return;
            if(!DirectRoute.Unchanged(item,check) || !await ConfirmHandler(n.id,family,check))
            {
                if(token==epoch)OfferCenter(n,"通知或目标应用已变化，已取消跳转。");
                return;
            }
            if(!SameSource(n,token))return;
            var options=new Windows.System.LauncherOptions{TargetApplicationPackageFamilyName=family,TreatAsUntrusted=true};
            bool launched=await Windows.System.Launcher.LaunchUriAsync(item.Destination,options);
            if(token!=epoch)return;
            if(launched && IsVisible)Dismiss();
            if(!launched)tray.Text="ToastFlow · 已取消或系统未能打开链接，卡片已保留";
        }
        catch(Exception){if(token==epoch)OfferCenter(n,"未能核对或打开该通知。");}
        finally{routeBusy=false;}
    }
}
