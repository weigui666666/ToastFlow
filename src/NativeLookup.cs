// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;

// Only called on explicit user request, off the WPF thread.
// Never invoke a notification, write a reply or click a button here.
internal static class NativeLookup
{
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    static PropertyCondition Named(string name)
    {
        return new PropertyCondition(AutomationElement.NameProperty,name);
    }
    internal static bool Eligible(string app, string[] lines)
    {
        return !String.IsNullOrWhiteSpace(app) && lines!=null &&
            lines.Length>=2 && lines.Length<=8 &&
            lines.All(x=>!String.IsNullOrWhiteSpace(x) && x.Length<=4096) &&
            lines.Distinct(StringComparer.Ordinal).Count()==lines.Length;
    }
    static AutomationElement Match(AutomationElement grid,string app,string[] lines)
    {
        var hits=grid.FindAll(TreeScope.Descendants,new AndCondition(Named(lines[0]),
            new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Text)));
        if(hits.Count>64)return null;
        AutomationElement found=null;
        foreach(AutomationElement text in hits)
        {
            var item=TreeWalker.RawViewWalker.GetParent(text);
            if(item==null || item.Current.ClassName!="ListViewItem")continue;
            var group=TreeWalker.RawViewWalker.GetParent(item);
            if(group==null || group.Current.ClassName!="ListViewHeaderItem" ||
                group.FindAll(TreeScope.Children,Named(app)).Count!=1)continue;
            if(!lines.All(line=>item.FindAll(TreeScope.Children,new AndCondition(Named(line),
                new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Text))).Count==1))continue;
            if(found!=null)return null;
            found=item;
        }
        return found;
    }

    internal static bool Focus(string app,string[] lines,Func<bool> valid)
    {
        if(!Eligible(app,lines)) return false;
        try
        {
            var timer=System.Diagnostics.Stopwatch.StartNew();
            var h=GetForegroundWindow();
            if(h==IntPtr.Zero)return false;
            var root=AutomationElement.FromHandle(h);
            if(root.Current.ClassName!="Windows.UI.Core.CoreWindow")return false;
            var grid=root.FindFirst(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.AutomationIdProperty,"NotificationCenterGrid"));
            if(grid==null)return false;
            Func<bool> active=()=>valid() && timer.ElapsedMilliseconds<3500 && h==GetForegroundWindow();
            var labels=grid.FindAll(TreeScope.Descendants,Named(app));
            AutomationElement header=null;
            foreach(AutomationElement label in labels)
            {
                var parent=TreeWalker.RawViewWalker.GetParent(label);
                if(parent==null || parent.Current.ClassName!="ListViewHeaderItem")continue;
                if(header!=null)return false;
                header=parent;
            }
            if(header==null || !active())return false;
            object action;
            if(!header.TryGetCurrentPattern(ExpandCollapsePattern.Pattern,out action))return false;
            var group=(ExpandCollapsePattern)action;
            if(group.Current.ExpandCollapseState==ExpandCollapseState.Collapsed)
            {
                if(!active())return false;
                group.Expand();
                Thread.Sleep(550);
            }
            var state=group.Current.ExpandCollapseState;
            if(state!=ExpandCollapseState.Expanded && state!=ExpandCollapseState.LeafNode)return false;
            var item=Match(grid,app,lines);
            if(item==null || item.Current.IsOffscreen || !active())return false;
            object pattern;
            if(item.TryGetCurrentPattern(ExpandCollapsePattern.Pattern,out pattern))
            {
                var exp=(ExpandCollapsePattern)pattern;
                if(exp.Current.ExpandCollapseState==ExpandCollapseState.Collapsed && active())
                {
                    exp.Expand();
                    Thread.Sleep(450);
                }
            }
            if(group.Current.ExpandCollapseState!=state)return false;
            var again=Match(grid,app,lines);
            if(again==null || !Automation.Compare(again,item) || !active())return false;
            var edits=again.FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Edit));
            var target=edits.Count==1?edits[0]:again;
            if(target.Current.IsOffscreen || !target.Current.IsEnabled || !active())return false;
            target.SetFocus();
            Thread.Sleep(100);
            return active() && Automation.Compare(target,AutomationElement.FocusedElement);
        }
        catch(Exception) {return false;}
    }
}
