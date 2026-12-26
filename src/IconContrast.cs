// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Xml;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

partial class ToastFlow
{
    sealed class IconPair
    {
        public BitmapSource Light, Dark;
        public BitmapSource For(bool dark) { return dark ? Dark : Light; }
    }

    static IconPair ResolveIcon(string root, string id)
    {
        // A listener can supply an AUMID without a usable Package object.
        // Resolve it before falling back to a shell tile with a baked-in plate.
        if (String.IsNullOrEmpty(root) && !String.IsNullOrEmpty(id) && id.IndexOf('!') > 0)
        {
            try
            {
                var info = Windows.ApplicationModel.AppInfo.GetFromAppUserModelId(id);
                if (info != null) root = info.Package.InstalledLocation.Path;
            }
            catch (Exception) { }
        }
        if (!String.IsNullOrEmpty(root))
        {
            try
            {
                var xml = new XmlDocument { XmlResolver = null };
                using (var reader = XmlReader.Create(Path.Combine(root, "AppxManifest.xml"),
                    new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 4194304 }))
                    xml.Load(reader);
                foreach (XmlElement app in xml.SelectNodes("//*[local-name()='Applications']/*[local-name()='Application']"))
                {
                    if (!String.Equals(app.GetAttribute("Id"), id.Substring(id.IndexOf('!') + 1), StringComparison.OrdinalIgnoreCase)) continue;
                    var v = app.SelectSingleNode("*[local-name()='VisualElements']") as XmlElement;
                    if (v == null) break;
                    string rel = v.GetAttribute("Square44x44Logo");
                    if (Path.IsPathRooted(rel) || rel.Contains(":") || rel.Contains("..") ||
                        !rel.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) break;
                    string stem = Path.Combine(root, rel.Substring(0, rel.Length - 4));
                    var pair = Prepare(Variant(stem, "lightunplated"), Variant(stem, "unplated"));
                    if (pair != null) return pair;
                    var plain = ReadAsset(stem + ".png") ?? ReadAsset(stem + ".scale-200.png");
                    if (plain != null) return Prepare(plain, null);
                    break;
                }
            }
            catch (Exception) { }
        }
        return Prepare(ShellLogo(id), null);
    }

    static BitmapSource Variant(string stem, string mode)
    {
        foreach (int size in new int[] {48, 64, 44, 40, 96, 32, 256, 24, 20, 16})
        {
            var bmp = ReadAsset(stem + ".targetsize-" + size + "_altform-" + mode + ".png");
            if (bmp != null) return bmp;
        }
        return null;
    }

    static BitmapSource ReadAsset(string path)
    {
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists || file.Length > 2097152) return null;
            using (var stream = file.OpenRead())
            {
                var bmp = BitmapFrame.Create(stream, BitmapCreateOptions.IgnoreImageCache, BitmapCacheOption.OnLoad);
                bmp.Freeze();
                return NormalizeIcon(bmp) == null ? null : bmp;
            }
        }
        catch (Exception) { return null; }
    }

    static IconPair Prepare(BitmapSource light, BitmapSource dark)
    {
        var a = NormalizeIcon(light);
        var b = NormalizeIcon(dark);
        if (a == null) return b;
        if (b != null) a.Dark = b.Dark;
        return a;
    }

    static IconPair NormalizeIcon(BitmapSource input)
    {
        if (input == null || input.PixelWidth > 512 || input.PixelHeight > 512) return null;
        var pixels = new FormatConvertedBitmap(input, PixelFormats.Bgra32, null, 0);
        int w = pixels.PixelWidth, h = pixels.PixelHeight;
        var data = new byte[w * h * 4];
        pixels.CopyPixels(data, w * 4, 0);
        int l = w, r = -1, t = h, b = -1;
        bool white = true, black = true, transparent = false;
        for (int y = 0; y < h; ++y)
            for (int x = 0; x < w; ++x)
            {
                int k = (y*w+x)*4;
                if (data[k+3] < 32) { transparent = true; continue; }
                l = Math.Min(l, x); r = Math.Max(r, x);
                t = Math.Min(t, y); b = Math.Max(b, y);
                white &= data[k] >= 235 && data[k+1] >= 235 && data[k+2] >= 235;
                black &= data[k] <= 20 && data[k+1] <= 20 && data[k+2] <= 20;
            }
        if (r < l) return null;
        var rect = new Int32Rect(l,t,r-l+1,b-t+1);
        var original = new CroppedBitmap(pixels, rect);
        original.Freeze();
        var result = new IconPair { Light = original, Dark = original };
        if (transparent && (white || black))
        {
            for (int i=0; i<data.Length; i+=4)
                data[i] = data[i+1] = data[i+2] = (byte)(white ? 25 : 255);
            var inverse = new CroppedBitmap(BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,data,w*4),rect);
            inverse.Freeze();
            if (white) result.Light = inverse; else result.Dark = inverse;
        }
        return result;
    }
}
