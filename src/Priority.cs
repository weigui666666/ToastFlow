// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Text;
using F=System.Windows.Forms;
partial class ToastFlow
{
    int bannerSeconds=3;
    void AddTimeout(F.ContextMenuStrip menu)
    {
        object saved=testing?null:Microsoft.Win32.Registry.GetValue(Pref,"BannerSeconds",3);
        if(saved is int && Array.IndexOf(new[]{0,2,3,5},(int)saved)>=0) bannerSeconds=(int)saved;
        var duration=new F.ToolStripMenuItem();
        Action refresh=delegate {
            foreach(F.ToolStripMenuItem item in duration.DropDownItems)
                {
                    item.Checked=(int)item.Tag==bannerSeconds;
                    if(item.Checked)duration.Text="显示时长 · "+item.Text;
                }
            hide.Interval=BannerDuration();
        };
        foreach(int option in new[]{2,3,5,0})
        {
            int seconds=option;
            var item=new F.ToolStripMenuItem(seconds==0?"跟随系统":seconds+" 秒"){Tag=seconds};
            item.Click+=delegate {
                bannerSeconds=seconds;
                if(!testing)SaveChoice("BannerSeconds",seconds);
                refresh();
                if(IsVisible) Layout();
            };
            duration.DropDownItems.Add(item);
        }
        refresh();
        menu.Items.Add(duration);
    }

    // Best-effort only. Windows does not expose a stable profile schema here.
    const string ProfileKey=@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\CloudStore\Store\Cache\DefaultAccount\$microsoft.quiethoursprofile.priorityonly$windows.data.notifications.quiethoursprofile\Current";
    byte[] profile;
    void RefreshPriority()
    {
        if(testing)return;
        try { profile=Microsoft.Win32.Registry.GetValue(ProfileKey,"Data",null) as byte[]; }
        catch { profile=null; }
        int before=notes.Count;
        if(profile==null || before==0)return;
        RemoveMatching(n=>PriorityMatch(profile,n.id));
        if(before!=notes.Count) {
            if(notes.Count==0)Clear();
            else if(IsVisible)Draw(0);
            else UpdateCount();
        }
    }
    static bool PriorityMatch(byte[] blob,string id)
    {
        if(blob==null||blob.Length<24||blob.Length>1048576||blob[16]!=67||blob[17]!=66||
           blob[18]!=1||blob[19]!=0||String.IsNullOrWhiteSpace(id)||id.Length>512||
           id.StartsWith("demo:",StringComparison.OrdinalIgnoreCase))return false;
        // Look only for exact length-delimited identifiers, never display-name substrings.
        foreach(Encoding encoding in new[]{Encoding.Unicode,Encoding.UTF8})
        {
            var size=encoding.GetByteCount(id);
            int count=encoding==Encoding.Unicode?id.Length:size;
            for(int i=20;i+size<blob.Length;i++)
            {
                int offset=i;
                if(count>=128 && blob[offset++]!=(byte)(128|(count&127)))continue;
                if(blob[offset++]!=(count>=128?count>>7:count)||offset+size>blob.Length)continue;
                if(String.Equals(encoding.GetString(blob,offset,size),id,StringComparison.OrdinalIgnoreCase))return true;
            }
        }
        return false;
    }
}
