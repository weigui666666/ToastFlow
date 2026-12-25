// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Runtime.InteropServices;
using System.Text;

// Never activate an AppsFolder item. Read identity only; no captions or command lines.
internal static class ExistingWindow
{
    [StructLayout(LayoutKind.Sequential, Pack=4)]
    internal struct Key { public Guid format; public uint index; }
    [StructLayout(LayoutKind.Sequential)]
    internal struct Value { public ushort type,a,b,c; public IntPtr text,extra; }
    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface Store
    {
        [PreserveSig] int Count(out uint count);
        [PreserveSig] int At(uint i,out Key key);
        [PreserveSig] int Get(ref Key key,out Value value);
        [PreserveSig] int Set(ref Key key,ref Value value);
        [PreserveSig] int Commit();
    }
    [DllImport("propsys.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    internal static extern int PSGetPropertyKeyFromName(string name,out Key key);
    [DllImport("shell32.dll")] internal static extern int SHGetPropertyStoreForWindow(IntPtr h,ref Guid iid,out Store store);
    [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int SHGetPropertyStoreFromParsingName(string name,IntPtr ctx,uint flags,ref Guid iid,out Store store);
    [DllImport("ole32.dll")] static extern int PropVariantClear(ref Value value);
    delegate bool Visit(IntPtr h,IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumWindows(Visit callback,IntPtr data);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h,int command);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h,uint cmd);
    [DllImport("user32.dll")] static extern int GetWindowLongW(IntPtr h,int index);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h,int attr,out int value,int size);
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access,bool inherit,uint pid);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int GetApplicationUserModelId(IntPtr process,ref uint length,StringBuilder id);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
    static extern bool QueryFullProcessImageName(IntPtr process,uint flags,StringBuilder path,ref uint size);

    static string Property(IntPtr h,string id,Key key)
    {
        Guid iid=typeof(Store).GUID;
        Store store=null;
        try
        {
            int hr=h!=IntPtr.Zero ? SHGetPropertyStoreForWindow(h,ref iid,out store)
                : SHGetPropertyStoreFromParsingName(@"shell:AppsFolder\"+id,IntPtr.Zero,0,ref iid,out store);
            if(hr<0 || store==null)return null;
            Value v;
            if(store.Get(ref key,out v)<0)return null;
            try { return v.type==31 ? Marshal.PtrToStringUni(v.text) : null; }
            finally { PropVariantClear(ref v); }
        }
        finally { if(store!=null)Marshal.ReleaseComObject(store); }
    }

    static bool Eligible(IntPtr h,out uint pid)
    {
        int cloak;
        pid=0;
        return IsWindowVisible(h) && GetWindow(h,4)==IntPtr.Zero &&
            (GetWindowLongW(h,-20)&0x08000080)==0 &&
            DwmGetWindowAttribute(h,14,out cloak,4)==0 && cloak==0 &&
            GetWindowThreadProcessId(h,out pid)!=0 && pid!=0;
    }

    static bool Same(string a,string b) {return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
    internal static IntPtr Find(string id, uint onlyPid=0)
    {
        if(String.IsNullOrWhiteSpace(id))return IntPtr.Zero;
        Key key;
        if(PSGetPropertyKeyFromName("System.AppUserModel.ID",out key)<0)return IntPtr.Zero;
        IntPtr best=IntPtr.Zero, fallback=IntPtr.Zero;
        uint owner=0, other=0;
        bool checkedLink=false;
        string exe=null;
        EnumWindows(delegate(IntPtr h,IntPtr ignored) {
            try
            {
                uint pid;
                if(!Eligible(h,out pid) || (onlyPid!=0 && onlyPid!=pid))return true;
                string identity=Property(h,null,key);
                if(String.IsNullOrEmpty(identity))
                {
                    var p=OpenProcess(0x1000,false,pid);
                    if(p==IntPtr.Zero)return true;
                    try
                    {
                        uint size=1024;
                        var name=new StringBuilder((int)size);
                        int result=GetApplicationUserModelId(p,ref size,name);
                        if(result==0)identity=name.ToString();
                        else if(result==15703 && fallback==IntPtr.Zero && !id.Contains("!"))
                        {
                            if(!checkedLink)
                            {
                                checkedLink=true;
                                Key pathKey;
                                if(PSGetPropertyKeyFromName("System.Link.TargetParsingPath",out pathKey)==0)
                                    exe=Property(IntPtr.Zero,id,pathKey);
                            }
                            if(!String.IsNullOrEmpty(exe) && exe.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))
                            {
                                size=32768;
                                var path=new StringBuilder((int)size);
                                if(QueryFullProcessImageName(p,0,path,ref size) && Same(path.ToString(),exe))
                                {fallback=h;other=pid;}
                            }
                        }
                    }
                    finally { CloseHandle(p); }
                }
                if(Same(identity,id)){best=h;owner=pid;return false;}
            }
            catch(COMException) {}
            return true;
        },IntPtr.Zero);
        if(best==IntPtr.Zero){best=fallback;owner=other;}
        uint current;
        return best!=IntPtr.Zero && Eligible(best,out current) && current==owner ? best : IntPtr.Zero;
    }

    internal static bool Focus(string id)
    {
        return Focus(id,0);
    }
    internal static bool Focus(string id,uint onlyPid)
    {
        var h=Find(id,onlyPid);
        if(h==IntPtr.Zero)return false;
        if(IsIconic(h))ShowWindowAsync(h,9);
        return GetForegroundWindow()==h || SetForegroundWindow(h);
    }
}
