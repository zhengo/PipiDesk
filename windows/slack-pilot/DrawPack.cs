using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
namespace DotDesk.Pilot
{
    // Build-time only. No external downloads or temporary user data.
    static class DrawPack
    {
        static void Frame(BinaryWriter output,FrameworkElement element,int x,int y){
            element.Measure(new Size(x,y));element.Arrange(new Rect(0,0,x,y));element.UpdateLayout();
            var bitmap=new RenderTargetBitmap(x*2,y*2,192,192,PixelFormats.Pbgra32);
            bitmap.Render(element);
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using(var buffer=new MemoryStream()){encoder.Save(buffer);output.Write((int)buffer.Length);output.Write(buffer.ToArray());}
        }
        [STAThread]static void Main(string[] args){
            using(var output=new BinaryWriter(File.Create(args[0]))){
                var art=new Character();
                var root=(Canvas)art.Child;
                output.Write((float)root.Width);output.Write((float)root.Height);
                output.Write((float)art.EyeCenter.X);output.Write((float)art.EyeCenter.Y);
                Frame(output,art,(int)root.Width,(int)root.Height);
                art.Lids.Opacity=0;
                Frame(output,art,(int)root.Width,(int)root.Height);
                for(int i=2;i<=7;i++)Frame(output,Costume.Create(i),100,92);
            }
        }
    }
}
