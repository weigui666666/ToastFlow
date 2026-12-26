// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Runtime.InteropServices;
partial class ToastFlow
{
    static void Require(bool ok, string issue) { if (!ok) throw new Exception(issue); }
    internal void StressDelivery()
    {
        var profileData=new List<byte>(new byte[20]);
        profileData[16]=67; profileData[17]=66; profileData[18]=1;
        string sampleId="Synthetic.App!Main";
        profileData.Add((byte)sampleId.Length);
        profileData.AddRange(System.Text.Encoding.Unicode.GetBytes(sampleId));
        profile=profileData.ToArray();
        Require(PriorityMatch(profile,sampleId.ToLowerInvariant()) && !PriorityMatch(profile,"Synthetic.App") &&
            !PriorityMatch(profile,"Other") && !PriorityMatch(new byte[0],sampleId),"priority match");
        PresentBatch(new List<Note>{new Note("A","Test","",""){id=sampleId}},()=>{throw new Exception("duplicate sound");});
        Require(notes.Count==0 && !IsVisible,"duplicate banner");
        profile=null;
        Require(BannerDuration().TotalSeconds==3,"timeout");
        Require(!tray.ContextMenuStrip.Items.Cast<System.Windows.Forms.ToolStripItem>().Any(i=>i.Text=="收起菜单"),"tray");
        Console.WriteLine("PASS synthetic priority filtering, sound, timeout and tray");
        Require(Marshal.SizeOf(typeof(CenterInput))==(IntPtr.Size==8?40:28),"input layout");
        Require(CenterShortcut(k=>false, events=>{
            Require(events.Select(x=>x.key.code).SequenceEqual(new ushort[]{91,78,78,91}),"shortcut");
            Require(events.Select(x=>x.key.flags).SequenceEqual(new uint[]{0,0,2,2}),"release");
            return 4;
        }),"shortcut send");
        Require(!CenterShortcut(k=>k==18, events=>{throw new Exception("modifier");}),"busy");
        int calls=0;
        Require(!CenterShortcut(k=>false, events=>{calls++;return 2;}) && calls==2,"partial send");
        CommitSnapshot(new HashSet<string>{"a"},0);
        CommitSnapshot(new HashSet<string>(),1000);
        CommitSnapshot(new HashSet<string>(),2000);
        Require(RecentlyMissing("a",3000) && !RecentlyMissing("a",16000),"gap expiry");
        var recovered=new HashSet<string>();
        var pending=SelectBatch(new[]{"a","b"},seen,recovered,x=>x,x=>DateTimeOffset.MinValue,
            x=>new Note(x,x,"",""),x=>RecentlyMissing(x,3000));
        Require(pending.Count==1 && pending[0].app=="b","gap replay");
        CommitSnapshot(recovered,3000);
        Require(missing.Count==0,"returned");
        CommitSnapshot(new HashSet<string>(Enumerable.Range(0,5000).Select(x=>x.ToString())),4000);
        CommitSnapshot(new HashSet<string>(),5000);
        Require(missing.Count==4096,"gap limit");
        ResetHistory();
        Require(seen==null && missing.Count==0,"session reset");
        Console.WriteLine("PASS simulated center shortcut, modifiers, partial send, snapshot gaps and reset");
        live=true;
        collectOnly=true;
        PresentBatch(new List<Note>{new Note("Test","A","","")},()=>{throw new Exception("quiet sound");});
        Require(notes.Count==1 && !IsVisible && showCards.Enabled && status.Text.Contains("仅收集"),"quiet batch");
        Clear();
        live=false;
        collectOnly=false;
        Console.WriteLine("PASS quiet: retained without display or sound");
        Require(!NativeLookup.Eligible(null,new[]{"title","body"}) &&
            !NativeLookup.Eligible("App",new[]{"title"}) &&
            !NativeLookup.Eligible("App",new[]{"a","a"}) &&
            NativeLookup.Eligible("App",new[]{"标题","正文"}),"lookup eligibility");
        var clickMenu=tray.ContextMenuStrip.Items.OfType<System.Windows.Forms.ToolStripMenuItem>()
            .Single(m=>m.Text=="点击通知正文");
        foreach(int choice in new[]{2,1,0})
        {
            clickMenu.DropDownItems[choice].PerformClick();
            Require(locateOnClick==(choice==2) && centerOnClick==(choice==1) &&
                clickMenu.DropDownItems.OfType<System.Windows.Forms.ToolStripMenuItem>().Count(x=>x.Checked)==1,
                "click preference");
        }
        Console.WriteLine("PASS lookup constraints, three click preferences");
        string family="Sample_abc",app=family+"!App";
        Require(DirectRoute.Owned(app,family,"",new[]{app}) &&
            DirectRoute.Owned(app,family,family,new[]{app}) &&
            !DirectRoute.Owned(app,family,"other",new[]{app}) &&
            !DirectRoute.Owned(app,family,null,new[]{app,app}) &&
            !DirectRoute.Owned(app,family,null,new[]{"other"}) &&
            !DirectRoute.Owned(app,family,null,new string[0]) &&
            !DirectRoute.Owned("Desktop",family,null,new[]{app}),"owner check");
        Require(DirectRoute.Parse("plain text")==null && DirectRoute.Parse(null)==null,"not a link");
        Console.WriteLine("PASS protocol target ownership and invalid inputs");
        var start = new DateTimeOffset(2020,1,1,0,0,0,TimeSpan.Zero);
        var history = new HashSet<string>();
        var current = new HashSet<string>();
        var input = Enumerable.Range(0,100000);
        Func<int,string> id = i=>i.ToString();
        Func<int,DateTimeOffset> time = i=>start.AddSeconds(i);
        int loaded=0;
        Func<int,Note> make = i=> {
            loaded++;
            return new Note("Sample",id(i),"",""){id="Synthetic."+i%3};
        };
        Require(SelectBatch(input.Take(100),null,history,id,time,make).Count==0 && loaded==0,"baseline");
        var batch=SelectBatch(input.Concat(input.Skip(99990)),history,current,id,time,make);
        Require(current.Count==100000 && loaded==30 && batch.Count==30,"capacity/dedup");
        Require(batch.Select(n=>n.title).SequenceEqual(input.Reverse().Take(30).Select(id)),"order");
        Require(SelectBatch(input,current,new HashSet<string>(),id,time,make).Count==0 && loaded==30,"replay");
        MergeBatch(batch,false);
        pos=12;
        var anchor=notes[pos];
        MergeBatch(new List<Note>{make(100001)},true);
        Require(pos==13 && notes[pos]==anchor,"anchor");
        MergeBatch(input.Take(30).Select(make).ToList(),true);
        Require(pos==0 && notes.Count==30,"evicted anchor");
        pos=10;
        anchor=notes[pos];
        nativeOnly["SYNTHETIC.0"]="Test";
        mutedUntil["SYNTHETIC.2"]=DateTime.UtcNow.AddMinutes(1);
        RemoveMatching(SkipLocal);
        Require(notes.Count==10 && notes[pos]==anchor,"route anchor");
        var filtered=SelectBatch(input.Take(500),new HashSet<string>(),new HashSet<string>(),id,i=>start,
            i=>{var n=make(i);return SkipLocal(n)?null:n;});
        Require(filtered.Count==30 && filtered.All(x=>x.id=="Synthetic.1") && filtered[0].title=="499","route before cap");
        mutedUntil.Clear();
        nativeOnly.Clear();
        var random=new Random(195);
        for(int i=0;i<2000;i++)
        {
            var fresh=Enumerable.Range(i,random.Next(1,31)).Select(make).ToList();
            MergeBatch(fresh,true);
            pos=random.Next(notes.Count);
            if(i%3==0) RemoveMatching(x=>x.id=="Synthetic.1");
            Require(notes.Count<=30 && pos>=0 && (notes.Count==0?pos==0:pos<notes.Count),"random cursor");
        }
        notes.Clear();
        var click=make(1);
        notes.Add(click);
        notes.Add(make(2));
        pos=1;
        Require(!TryOpenNote(click,idValue=>false) && notes.Count==2,"failed launch");
        Require(!TryOpenNote(click,idValue=>{throw new Exception();}) && notes.Count==2,"exception");
        Require(TryOpenNote(click,idValue=>idValue==click.id) && notes.Count==1 && pos==0,"no icon");
        Require(!TryOpenNote(click,idValue=>true),"stale click");
        Require(!ValidApp("demo:unknown") && !ValidApp("https://example.invalid") &&
            !ValidApp("..") && !ValidApp(null) && ValidApp("Sample.Package_123!App"),"app identity");
        Require(Marshal.SizeOf(typeof(ExistingWindow.Value))==(IntPtr.Size==8?24:16),"property value layout");
        Console.WriteLine("PASS 100000 unique records, 10 duplicates, 30 materialized; routing, replay, 2000 queue changes, activation inputs");
    }
}
class DeliveryTests
{
    [STAThread] static void Main()
    {
        var a=new Application {ShutdownMode=ShutdownMode.OnExplicitShutdown};
        try {new ToastFlow(true).StressDelivery();}
        finally {a.Shutdown();}
    }
}
