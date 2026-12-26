// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using F=System.Windows.Forms;

partial class ToastFlow
{
    readonly Dictionary<string,string> nativeOnly=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    void InitNative(F.ContextMenuStrip trayMenu)
    {
        if(!testing){
            var items=Microsoft.Win32.Registry.GetValue(Pref,"NativeApps",null) as string[];
            if(items!=null) foreach(string row in items){
                int idx=row.IndexOf('\t');
                if(idx>0) nativeOnly[row.Substring(0,idx)]=row.Substring(idx+1);
            }
        }
        var menu=new F.ToolStripMenuItem("仅由 Windows 提醒");
        menu.DropDownItems.Add("选择应用");
        menu.DropDownOpening+=(s,e)=>{
            var list=menu.DropDownItems;
            var old=list.Cast<F.ToolStripItem>().ToArray();
            list.Clear();
            foreach(var item in old)item.Dispose();
            list.Add("点应用名称恢复 ToastFlow 提醒").Enabled=false;
            if(nativeOnly.Count==0)list.Add("暂无应用 · 从卡片 … 添加").Enabled=false;
            foreach(var pair in nativeOnly.OrderBy(x=>x.Value)){
                string id=pair.Key;
                list.Add(pair.Value.Replace("&","&&"),null,(o,a)=>{
                    nativeOnly.Remove(id);
                    SaveNative();
                }).ToolTipText=id;
            }
            list.Add(new F.ToolStripSeparator());
            list.Add("打开系统通知设置",null,(o,a)=>System.Diagnostics.Process.Start("ms-settings:notifications"));
        };
        trayMenu.Items.Add(menu);
    }
    void SaveNative(){
        if(!testing) SaveChoice("NativeApps",nativeOnly.Select(x=>x.Key+"\t"+x.Value).ToArray());
    }
    void AddNativeAction(ContextMenu m,Note n){
        if(!live||String.IsNullOrWhiteSpace(n.id)||n.id.StartsWith("demo:"))return;
        var option=new MenuItem{Header="此应用仅由 Windows 提醒…"};
        option.Click+=(s,e)=>{
            if(MessageBox.Show("请先确认「"+n.app+"」已加入 Windows 请勿打扰的优先通知列表。\n\nToastFlow 将停止该应用的全部卡片和提示音，不修改系统设置。未设为优先时，消息可能只进入通知中心。\n\n可从托盘菜单「仅由 Windows 提醒」恢复。继续吗？","ToastFlow",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes) RouteNative(n);
        };
        m.Items.Add(option);
        m.Items.Add(new Separator());
    }
    void RouteNative(Note n){
        nativeOnly[n.id]=n.app;
        SaveNative();
        mutedUntil.Remove(n.id);
        RemoveMatching(x=>nativeOnly.ContainsKey(x.id));
        if(notes.Count==0){Clear();return;}
        pos=Math.Min(pos,notes.Count-1);
        Draw(0);
    }
    bool SkipLocal(Note n){return nativeOnly.ContainsKey(n.id)||PriorityMatch(profile,n.id)||Muted(n);}
}
