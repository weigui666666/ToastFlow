// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

internal static class DirectRoute
{
    internal sealed class Candidate
    {
        internal Uri Destination;
        internal bool Reply;
        internal string Target;
    }

    internal static Uri Parse(string value)
    {
        Uri uri;
        if (String.IsNullOrWhiteSpace(value) || value.Length>1800 ||
            value.Any(c=>Char.IsControl(c) || Char.IsWhiteSpace(c) || Char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format) ||
            value.IndexOfAny(new[]{'\\','"','<','>'})>=0 ||
            !Uri.TryCreate(value,UriKind.Absolute,out uri) ||
            !value.StartsWith(uri.Scheme+"://",StringComparison.OrdinalIgnoreCase) ||
            uri.IsFile || uri.IsUnc || String.IsNullOrEmpty(uri.Host) ||
            !String.IsNullOrEmpty(uri.UserInfo) || uri.Port!=-1 ||
            !uri.IsWellFormedOriginalString()) return null;
        switch(uri.Scheme)
        {
            case "http":case "https":case "ftp":case "file":case "mailto":
            case "data":case "javascript":case "shell":case "search":case "about":
                return null;
        }
        if(uri.Scheme.StartsWith("ms-",StringComparison.OrdinalIgnoreCase))return null;
        return uri;
    }

    // Never use display text or button arguments as a launch URI.
    internal static Candidate Select(IEnumerable<XmlDocument> docs,string[] lines)
    {
        if(lines==null || lines.Length<2 || lines.Length>8 || lines.Any(String.IsNullOrWhiteSpace))return null;
        Candidate found=null;
        int count=0;
        foreach(var doc in docs)
        {
            if(++count>256 || doc==null)return null;
            var text=doc.SelectNodes("/toast/visual/binding/text").Select(n=>n.InnerText)
                .Where(x=>!String.IsNullOrWhiteSpace(x));
            if(!text.SequenceEqual(lines,StringComparer.Ordinal))continue;
            if(found!=null)return null;
            var root=doc.DocumentElement;
            found=new Candidate{Target=root.GetAttribute("protocolActivationTargetApplicationPfn")};
            if(root.GetAttribute("activationType")=="protocol")
                found.Destination=Parse(root.GetAttribute("launch"));
            foreach(XmlElement input in doc.SelectNodes("/toast/actions/input[@type='text']"))
            {
                string key=input.GetAttribute("id");
                if(!String.IsNullOrEmpty(key) && doc.SelectNodes("/toast/actions/action")
                    .Cast<XmlElement>().Any(a=>a.GetAttribute("hint-inputId")==key))
                    found.Reply=true;
            }
        }
        return found;
    }

    internal static bool Owned(string app,string family,string target,IEnumerable<string> handlers)
    {
        return !String.IsNullOrWhiteSpace(family) && !String.IsNullOrEmpty(app) &&
            app.StartsWith(family+"!",StringComparison.OrdinalIgnoreCase) &&
            app.Length>family.Length+1 &&
            (String.IsNullOrEmpty(target) || String.Equals(target,family,StringComparison.OrdinalIgnoreCase)) &&
            handlers!=null && handlers.Count()==1 && String.Equals(handlers.First(),app,StringComparison.OrdinalIgnoreCase);
    }

    internal static bool Unchanged(Candidate before,Candidate after)
    {
        return before!=null && after!=null && before.Destination!=null && after.Destination!=null &&
            before.Destination.OriginalString==after.Destination.OriginalString && before.Target==after.Target;
    }

    internal static Candidate Read(string app,string[] lines)
    {
        return Select(ToastNotificationManager.History.GetHistory(app).Select(n=>n.Content),lines);
    }
}
