// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

partial class ToastFlow
{
    const int Capacity = 30;
    // Retain identifiers, never text, across brief gaps in the system snapshot.
    readonly Dictionary<string,long> missing = new Dictionary<string,long>();
    void ResetHistory()
    {
        seen = null;
        missing.Clear();
    }

    void CommitSnapshot(HashSet<string> current, long now)
    {
        if (seen != null)
        {
            foreach (var key in missing.Keys.ToArray())
                if (current.Contains(key) || missing[key] <= now) missing.Remove(key);
            foreach (var key in seen)
            {
                if (missing.Count >= 4096) break;
                if (!current.Contains(key)) missing[key] = now + 15000;
            }
        }
        seen = current;
    }

    void PauseLocal()
    {
        if (paused) return;
        paused = true;
        ResetHistory();
        Clear();
        RefreshMenu();
    }

    // Mark the whole snapshot seen, including overflow. Only materialize
    // eligible cards, newest first. The initial snapshot is never replayed.
    static List<Note> SelectBatch<T>(IEnumerable<T> snapshot, HashSet<string> previous,
        HashSet<string> keys, Func<T,string> keyOf, Func<T,DateTimeOffset> timeOf, Func<T,Note> create, Func<string,bool> recent = null)
    {
        var result = new List<Note>();
        var added = snapshot.Where(x => {
            var k = keyOf(x);
            return keys.Add(k) && previous != null && !previous.Contains(k) && (recent == null || !recent(k));
        }).Reverse().OrderByDescending(timeOf);
        foreach (var item in added)
        {
            var note = create(item);
            if (note != null) result.Add(note);
            if (result.Count == Capacity) break;
        }
        return result;
    }

    void PresentBatch(List<Note> fresh, Action sound)
    {
        bool keep = expanded && IsVisible;
        MergeBatch(fresh, keep);
        if (collectOnly)
        {
            if (IsVisible) Draw(0); else UpdateCount();
            return;
        }
        sound();
        if (keep) { Draw(0); RaiseCards(); }
        else Open();
    }

    void MergeBatch(List<Note> fresh, bool keep)
    {
        var anchor = keep && pos < notes.Count ? notes[pos] : null;
        notes.InsertRange(0, fresh);
        if (notes.Count > Capacity) notes.RemoveRange(Capacity, notes.Count-Capacity);
        pos = anchor == null ? 0 : Math.Max(0, notes.IndexOf(anchor));
    }

    void RemoveMatching(Predicate<Note> predicate)
    {
        var anchor = pos < notes.Count ? notes[pos] : null;
        notes.RemoveAll(predicate);
        pos = Math.Max(0, notes.IndexOf(anchor));
    }

    [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
    struct ExecuteInfo
    {
        public int size, mask;
        public IntPtr owner;
        public string verb, file, parameters, directory;
        public int show;
        public IntPtr instance, item, className, classKey;
        public uint hotKey;
        public IntPtr icon, process;
    }
    [DllImport("shell32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
    static extern int SHParseDisplayName(string name, IntPtr ctx, out IntPtr item, uint flags, IntPtr attrs);
    [DllImport("shell32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
    static extern bool ShellExecuteExW(ref ExecuteInfo info);

    static bool LaunchApplication(string id)
    {
        if (!ValidApp(id)) return false;
        IntPtr item = IntPtr.Zero;
        try
        {
            if (SHParseDisplayName(@"shell:AppsFolder\" + id, IntPtr.Zero, out item, 0, IntPtr.Zero) < 0 ||
                item == IntPtr.Zero) return false;
            // SEE_MASK_INVOKEIDLIST | SEE_MASK_FLAG_NO_UI. Use the shell item,
            // not a command line, and never pass the notification body.
            var info = new ExecuteInfo { size = Marshal.SizeOf(typeof(ExecuteInfo)), mask = 0x40c,
                item = item, show = 1 };
            return ShellExecuteExW(ref info);
        }
        finally { if (item != IntPtr.Zero) Marshal.FreeCoTaskMem(item); }
    }
}
