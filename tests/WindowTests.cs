// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Windows.Forms;
using System.Runtime.InteropServices;
class WindowTests
{
    [STAThread] static void Main()
    {
        uint pid=(uint)System.Diagnostics.Process.GetCurrentProcess().Id;
        string id="ToastFlow.Test!"+Guid.NewGuid().ToString("N");
        using(var f=new Form { Text="ToastFlow window test", Width=220, Height=84 })
        {
            var h=f.Handle;
            var iid=typeof(ExistingWindow.Store).GUID;
            ExistingWindow.Store store;
            Marshal.ThrowExceptionForHR(ExistingWindow.SHGetPropertyStoreForWindow(h,ref iid,out store));
            ExistingWindow.Key k;
            Marshal.ThrowExceptionForHR(ExistingWindow.PSGetPropertyKeyFromName("System.AppUserModel.ID",out k));
            var v=new ExistingWindow.Value { type=31,text=Marshal.StringToCoTaskMemUni(id) };
            try
            {
                Marshal.ThrowExceptionForHR(store.Set(ref k,ref v));
                f.Show(); Application.DoEvents();
                if(ExistingWindow.Find(id,pid)!=h || ExistingWindow.Find(id+"X",pid)!=IntPtr.Zero)throw new Exception("identity");
                f.WindowState=FormWindowState.Minimized;Application.DoEvents();
                if(ExistingWindow.Find(id,pid)!=h)throw new Exception("minimized");
                bool focused=ExistingWindow.Focus(id,pid);
                for(int i=0;i<20 && f.WindowState==FormWindowState.Minimized;i++)
                { Application.DoEvents(); System.Threading.Thread.Sleep(10); }
                if(f.WindowState==FormWindowState.Minimized)throw new Exception("not restored");
                Console.WriteLine("PASS restored; foreground request: "+focused);
                f.Hide();
                if(ExistingWindow.Find(id,pid)!=IntPtr.Zero)throw new Exception("hidden");
                Console.WriteLine("PASS window identity, mismatch, minimized and hidden");
            }
            finally
            {
                Marshal.FreeCoTaskMem(v.text); v=new ExistingWindow.Value();
                store.Set(ref k,ref v);Marshal.ReleaseComObject(store);
            }
        }
    }
}
