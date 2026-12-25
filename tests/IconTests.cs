// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

partial class ToastFlow
{
    static void CheckIcon(bool ok, string msg) { if (!ok) throw new Exception(msg); }
    static BitmapSource Sample(int size, byte value, bool color, bool empty)
    {
        var d = new byte[size*size*4];
        for(int y=1;y<size-1;y++)
        for(int x=1;x<size-1;x++)
        {
            int k=(y*size+x)*4;
            d[k]=d[k+1]=d[k+2]=value;
            if(color && x==size/2) d[k+1]=128;
            d[k+3]=(byte)(empty?0:x==1?128:255);
        }
        return BitmapSource.Create(size,size,96,96,PixelFormats.Bgra32,null,d,size*4);
    }
    static BitmapSource RenderIcon(BitmapSource bmp, int size, bool night)
    {
        var v=new DrawingVisual();
        using(var c=v.RenderOpen())
        {
            c.DrawRectangle(night?Brushes.Black:Brushes.White,null,new Rect(0,0,size,size));
            c.DrawImage(bmp,new Rect(0,0,size,size));
        }
        var target=new RenderTargetBitmap(size,size,96,96,PixelFormats.Pbgra32);
        target.Render(v);
        return target;
    }
    internal static void TestIcons(string[] args)
    {
        string stem=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
        string bad=stem+".targetsize-48_altform-unplated.png";
        string blank=stem+".targetsize-64_altform-unplated.png";
        string good=stem+".targetsize-44_altform-unplated.png";
        try
        {
            File.WriteAllText(bad,"not an image");
            foreach(var path in new[]{blank,good})
            {
                var png=new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(Sample(44,0,false,path==blank)));
                using(var stream=File.Create(path)) png.Save(stream);
            }
            CheckIcon(Variant(stem,"unplated")!=null && Variant(stem,"lightunplated")==null,"asset fallback");
        }
        finally { File.Delete(bad); File.Delete(blank); File.Delete(good); }
        int count=0;
        CheckIcon(Prepare(null,null)==null && Prepare(Sample(16,0,false,true),null)==null,"empty");
        CheckIcon(Prepare(Sample(513,0,false,false),null)==null,"oversize");
        foreach(int size in new int[]{16,24,32,48,64,256})
        foreach(byte value in new byte[]{0,255})
        foreach(bool color in new bool[]{false,true})
        foreach(bool darkMode in new bool[]{false,true})
        foreach(int output in new int[]{16,20,24,28,32,40,48,64})
        {
            var sample=Sample(size,value,color,false);
            var pair=Prepare(sample,null);
            var bmp=pair.For(darkMode);
            CheckIcon(bmp.IsFrozen && bmp.PixelWidth==size-2 && bmp.PixelHeight==size-2,"bounds");
            var d=new byte[4];
            bmp.CopyPixels(new Int32Rect(0,0,1,1),d,4,0);
            CheckIcon(d[3]==128 && (color?d[0]==value:darkMode?d[0]>230:d[0]<30),"contrast/alpha");
            var rendered=RenderIcon(bmp,output,darkMode);
            rendered.CopyPixels(new Int32Rect(output/2,output/2,1,1),d,4,0);
            CheckIcon(d[3]==255 && (color || (darkMode?d[0]>230:d[0]<30)),"render");
            count++;
        }
        Console.WriteLine("PASS icon rendering: "+count+", empty, missing, oversized");
        if(args.Length!=3) return;
        var app=Windows.ApplicationModel.AppInfo.GetFromAppUserModelId(args[0]);
        var first=ResolveIcon(app.Package.InstalledLocation.Path,args[0]);
        var second=ResolveIcon(null,args[1]);
        CheckIcon(first!=null && second!=null,"real resources");
        var view=new DrawingVisual();
        using(var c=view.RenderOpen())
        {
            for(int row=0;row<2;row++)
            {
                c.DrawRectangle(row==0?Brushes.White:Brushes.DimGray,null,new Rect(0,row*80,320,80));
                int col=0;
                foreach(var item in new[]{first,second})
                {
                    var bmp=item.For(row==1);
                    var d=new byte[bmp.PixelWidth*bmp.PixelHeight*4];
                    bmp.CopyPixels(d,bmp.PixelWidth*4,0);
                    int visible=0,blue=0,empty=0;
                    for(int k=0;k<d.Length;k+=4)
                    {
                        if(d[k+3]<32){empty++;continue;}
                        visible++;
                        if(d[k]>d[k+2]+80)blue++;
                    }
                    Console.WriteLine("row={0} col={1} visible={2} transparent={3} blue={4}",row,col,visible,empty,blue);
                    if(col==0)CheckIcon(blue==0 && empty>0,"plated icon");
                    c.DrawImage(bmp,new Rect(20+col*160,28+row*80,24,24));
                    c.DrawImage(bmp,new Rect(72+col*160,16+row*80,48,48));
                    col++;
                }
            }
        }
        var result=new RenderTargetBitmap(320,160,96,96,PixelFormats.Pbgra32);
        result.Render(view);
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(result));
        using(var f=new FileStream(args[2],FileMode.CreateNew)) encoder.Save(f);
    }
}
class IconTests
{
    [STAThread] static void Main(string[] args) { ToastFlow.TestIcons(args); }
}
