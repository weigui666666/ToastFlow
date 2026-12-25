// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Runtime.InteropServices;
using System.Windows;
using F = System.Windows.Forms;

partial class ToastFlow
{
    readonly System.Diagnostics.Stopwatch historyTime = System.Diagnostics.Stopwatch.StartNew();
    bool RecentlyMissing(string key, long now)
    {
        long until;
        return missing.TryGetValue(key, out until) && until > now;
    }

    bool centerOnClick, locateOnClick, collectOnly, centerPending;
    void InitCenter(F.ContextMenuStrip menu)
    {
        centerOnClick = !testing && Equals(Microsoft.Win32.Registry.GetValue(Pref,"CenterOnClick",0),1);
        locateOnClick = !testing && Equals(Microsoft.Win32.Registry.GetValue(Pref,"LocateOnClick",0),1);
        collectOnly = !testing && Equals(Microsoft.Win32.Registry.GetValue(Pref,"CollectOnly",0),1);
        var target = new F.ToolStripMenuItem("点击通知正文");
        var choices = new [] { "切换到已有窗口（不启动应用）", "打开系统通知中心", "定位原通知 / 回复（实验性）" };
        for(int i=0;i<choices.Length;i++)
        {
            int index=i;
            var item=new F.ToolStripMenuItem(choices[i]);
            item.Checked=index==(locateOnClick?2:centerOnClick?1:0);
            item.Click+=(s,e)=>{
                foreach(F.ToolStripMenuItem other in target.DropDownItems) other.Checked=other==item;
                locateOnClick=index==2;
                centerOnClick=index==1;
                if(!testing)
                {
                    SaveChoice("CenterOnClick",centerOnClick?1:0);
                    SaveChoice("LocateOnClick",locateOnClick?1:0);
                }
            };
            target.DropDownItems.Add(item);
        }
        menu.Items.Add(target);
        var quiet = new F.ToolStripMenuItem("只收集卡片，不弹窗或响铃") { CheckOnClick=true, Checked=collectOnly };
        quiet.Click += (s,e) => {
            collectOnly=quiet.Checked;
            if (collectOnly && IsVisible) Dismiss();
            UpdateCount();
            if (!testing) SaveChoice("CollectOnly",collectOnly?1:0);
        };
        menu.Items.Add(quiet);
        menu.Items.Add("打开系统通知中心（Win + N）",null,(s,e)=>QueueCenter());
    }

    // INPUT is 40 bytes on x64 and 28 on x86 (union sized for MOUSEINPUT).
    [StructLayout(LayoutKind.Sequential)]
    struct CenterInput
    {
        public uint type;
        public CenterKey key;
        public uint padding1, padding2;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct CenterKey
    {
        public ushort code, scan;
        public uint flags, time;
        public UIntPtr extra;
    }
    [DllImport("user32.dll")]
    static extern uint SendInput(uint count, CenterInput[] items, int size);
    static CenterInput KeyEvent(ushort code, bool up)
    {
        return new CenterInput { type=1, key=new CenterKey {code=code, flags=up?2u:0u} };
    }
    static bool CenterShortcut(Func<int,bool> down, Func<CenterInput[],uint> send)
    {
        foreach (int key in new[]{16,17,18,91,92,78}) if (down(key)) return false;
        var keys=new[]{KeyEvent(91,false),KeyEvent(78,false),KeyEvent(78,true),KeyEvent(91,true)};
        uint count=send(keys);
        if (count==2) send(new[]{keys[2],keys[3]});
        else if (count==1 || count==3) send(new[]{keys[3]});
        return count==4;
    }
    void QueueCenter(Note target = null)
    {
        if (testing || centerPending) return;
        centerPending=true;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(async ()=>{
            try {
                if (target != null && (!live || !notes.Contains(target))) return;
                bool sent=CenterShortcut(k=>(GetAsyncKeyState(k)&0x8000)!=0,
                    events=>SendInput((uint)events.Length,events,Marshal.SizeOf(typeof(CenterInput))));
                if (sent)
                {
                    if (IsVisible) Dismiss();
                    if (target == null) return;
                    var lines = target.originalLines;
                    int token = epoch;
                    if (!NativeLookup.Eligible(target.app,lines) ||
                        notes.Exists(x=>x!=target && x.app==target.app && x.title==target.title && x.body==target.body))
                    {
                        LookupStatus(false);
                        return;
                    }
                    await System.Threading.Tasks.Task.Delay(650);
                    if (!live || token!=epoch || !notes.Contains(target)) return;
                    var found = await System.Threading.Tasks.Task.Run(() =>
                        NativeLookup.Focus(target.app,lines,()=>token==System.Threading.Volatile.Read(ref epoch)));
                    if (live && token==epoch) LookupStatus(found);
                }
                else MessageBox.Show("未能发送快捷键。请松开修饰键后按 Win + N 查看原通知。","ToastFlow");
            } finally { centerPending=false; }
        }));
    }
    void LookupStatus(bool found)
    {
        tray.Text = found ? "ToastFlow · 原通知已定位，请在系统中操作" :
            "ToastFlow · 无法唯一定位，请在通知中心手动选择";
    }
}
