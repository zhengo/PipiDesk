using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using Forms=System.Windows.Forms;
namespace DotDesk.Pilot
{
    // A single top-down premultiplied surface. Keep its DC between frames.
    internal class Surface : Forms.NativeWindow, IDisposable
    {
        [StructLayout(LayoutKind.Sequential)] struct Info {
            internal int size,width,height;internal short planes,bpp;
            internal int compression,imageSize,x,y,colors,important;
        }
        [StructLayout(LayoutKind.Sequential)] struct Blend {internal byte operation,flags,alpha,format;}
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc,ref Info header,uint usage,out IntPtr bits,IntPtr file,uint offset);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr handle);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("user32.dll",SetLastError=true)] static extern bool UpdateLayeredWindow(IntPtr window,IntPtr screen,IntPtr target,ref Size size,IntPtr source,ref Point origin,int key,ref Blend blend,int flags);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr window,int command);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window,IntPtr after,int x,int y,int width,int height,int flags);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool SetWindowText(IntPtr window,string text);
        internal readonly Dispatcher Dispatcher=Dispatcher.CurrentDispatcher;
        internal bool IsVisible{get;private set;}
        string title;
        internal string Title{get{return title;}set{title=value;SetWindowText(Handle,value);}}
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr window,int index);
        internal bool Topmost{get{return (GetWindowLong(Handle,-20)&8)!=0;}set{SetWindowPos(Handle,new IntPtr(value?-1:-2),0,0,0,0,0x13);}}
        IntPtr dc,dib,original;
        Bitmap front;
        Graphics painter;
        internal Surface(bool pass=false,bool top=false){
            CreateHandle(new Forms.CreateParams{Caption="DotDesk",Style=unchecked((int)0x80000000),ExStyle=0x08080080|(pass?32:0)|(top?8:0),Width=1,Height=1});
        }
        internal Graphics Begin(int w,int h){
            int width=Math.Max(1,(int)Math.Round(w*Desktop.GetDpiForWindow(Handle)/96.0));
            int height=Math.Max(1,(int)Math.Round(h*Desktop.GetDpiForWindow(Handle)/96.0));
            if(front==null || width!=front.Width || height!=front.Height){
                Release();
                var info=new Info{size=40,width=width,height=-height,planes=1,bpp=32};
                dc=CreateCompatibleDC(IntPtr.Zero);
                IntPtr bits;
                dib=CreateDIBSection(dc,ref info,0,out bits,IntPtr.Zero,0);
                if(dib==IntPtr.Zero||dc==IntPtr.Zero){Release();throw new Win32Exception();}
                original=SelectObject(dc,dib);
                front=new Bitmap(width,height,width*4,PixelFormat.Format32bppPArgb,bits);
                painter=Graphics.FromImage(front);
                painter.SmoothingMode=SmoothingMode.AntiAlias;
                painter.InterpolationMode=InterpolationMode.HighQualityBilinear;
                painter.PixelOffsetMode=PixelOffsetMode.HighQuality;
                painter.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            }
            painter.ResetTransform();painter.Clear(Color.Transparent);
            painter.ScaleTransform(width/(float)w,height/(float)h);
            return painter;
        }
        internal void Present(){
            painter.Flush();
            var origin=Point.Empty;var size=front.Size;var blend=new Blend{alpha=255,format=1};
            if(!UpdateLayeredWindow(Handle,IntPtr.Zero,IntPtr.Zero,ref size,dc,ref origin,0,ref blend,2)){
                if(Handle!=IntPtr.Zero && Desktop.Rect(Handle).Size!=size)throw new Win32Exception();
            }
        }
        internal void Snapshot(string path,bool light){
            using(var image=new Bitmap(front.Width,front.Height)){
                using(var g=Graphics.FromImage(image)){
                    if(light)g.Clear(Color.FloralWhite);
                    g.DrawImageUnscaled(front,0,0);
                }
                image.Save(path,ImageFormat.Png);
            }
        }
        internal void Reveal(){if(!IsVisible){ShowWindow(Handle,4);IsVisible=true;}}
        internal void Hide(){if(IsVisible){ShowWindow(Handle,0);IsVisible=false;}}
        void Release(){
            if(painter!=null){painter.Dispose();painter=null;}
            if(front!=null){front.Dispose();front=null;}
            if(original!=IntPtr.Zero)SelectObject(dc,original);
            if(dib!=IntPtr.Zero)DeleteObject(dib);
            if(dc!=IntPtr.Zero)DeleteDC(dc);
            original=dib=dc=IntPtr.Zero;
        }
        public void Dispose(){Hide();Release();if(Handle!=IntPtr.Zero)DestroyHandle();}
    }

    internal sealed class Tip : IDisposable
    {
        Surface panel;
        readonly DispatcherTimer timer=new DispatcherTimer();
        internal Tip(){timer.Tick+=delegate{Dismiss();};}
        internal void Dismiss(){timer.Stop();if(panel!=null)panel.Hide();}
        public void Dispose(){Dismiss();if(panel!=null)panel.Dispose();}
        internal Surface Feedback{get{return panel;}}
        internal void Snooze(IntPtr pet,string text,int minutes,bool top){
            Dismiss();
            if(panel==null)panel=new Surface(true);
            panel.Topmost=top;
            const int w=300;
            using(var label=new Font("Microsoft YaHei UI",12,GraphicsUnit.Pixel))
            using(var body=new Font("Microsoft YaHei UI",15,FontStyle.Bold,GraphicsUnit.Pixel))
            using(var gold=new SolidBrush(Color.FromArgb(255,236,172)))
            using(var center=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center}){
                for(int pass=0;pass<2;pass++){
                    int h=60+23*((text.Length+15)/16);
                    var g=panel.Begin(w,h);
                    Round(g,Brushes.Wheat,0,0,w,h,17);Round(g,Brushes.FloralWhite,1,1,w-2,h-2,16);
                    g.DrawString("本地提醒",label,Brushes.Sienna,14,14);
                    Round(g,gold,166,10,120,24,11);
                    g.DrawString(minutes+" 分钟后再提醒",label,Brushes.SaddleBrown,new RectangleF(166,10,120,24),center);
                    g.DrawString(text,body,Brushes.Black,new RectangleF(14,43,w-28,h-49));
                    panel.Present();
                    Desktop.Move(panel.Handle,Desktop.Beside(Desktop.Rect(pet),Desktop.Rect(panel.Handle).Size,Forms.Screen.FromHandle(pet).WorkingArea));
                }
                panel.Reveal();
            }
            timer.Interval=TimeSpan.FromSeconds(6);timer.Start();
        }
        internal void Tell(IntPtr pet,string text,int ms){
            Dismiss();
            if(panel==null)panel=new Surface(true);
            panel.Topmost=true;
            using(var font=new Font("Microsoft YaHei UI",13,GraphicsUnit.Pixel))
            using(var label=new Font("Microsoft YaHei UI",11,FontStyle.Bold,GraphicsUnit.Pixel)){
                int w=91+Forms.TextRenderer.MeasureText(text,font).Width;
                var g=panel.Begin(w,36);
                using(var ink=new SolidBrush(Color.FromArgb(41,39,45)))
                using(var gold=new SolidBrush(Color.FromArgb(255,215,76))){
                    Round(g,ink,0,0,w,36,17);Round(g,gold,7,6,60,24,10);
                    g.DrawString("本地提示",label,ink,12,10);g.DrawString(text,font,Brushes.White,74,8);
                }
                panel.Present();
                Desktop.Move(panel.Handle,Desktop.Beside(Desktop.Rect(pet),Desktop.Rect(panel.Handle).Size,Forms.Screen.FromHandle(pet).WorkingArea));panel.Reveal();
            }
            if(ms>0){timer.Interval=TimeSpan.FromMilliseconds(ms);timer.Start();}
        }
        internal static void Round(Graphics g,Brush fill,int x,int y,int w,int h,int r){
            using(var p=new GraphicsPath()){
                int d=2*r;
                p.AddArc(x,y,d,d,180,90);p.AddArc(x+w-d,y,d,d,270,90);
                p.AddArc(x+w-d,y+h-d,d,d,0,90);p.AddArc(x,y+h-d,d,d,90,90);
                p.CloseFigure();g.FillPath(fill,p);
            }
        }
    }
    internal sealed class ReminderWindow : Surface
    {
        readonly string[] labels={"完成","+5 分","+10 分","+30 分","跳过"};
        readonly int[] minutes={0,5,10,30,-1};
        readonly Action<int> action;
        const int Width=300;
        int over=-1,down=-1,height;
        string title,message;
        internal bool IsMouseOver{get{return Desktop.Rect(Handle).Contains(Forms.Cursor.Position);}}
        internal ReminderWindow(Action<int> callback){action=callback;}
        internal void Open(IntPtr parent,string name,string text,bool onTop){
            over=down=-1;title="本地提醒  ·  "+name;message=text;
            Topmost=onTop;Paint();
            var work=Forms.Screen.FromHandle(parent).WorkingArea;
            Desktop.Move(Handle,Desktop.Beside(Desktop.Rect(parent),Desktop.Rect(Handle).Size,work));
            Paint();Desktop.Move(Handle,Desktop.Beside(Desktop.Rect(parent),Desktop.Rect(Handle).Size,work));
            Reveal();
        }
        void Paint(){
            height=message.Length>48?192:message.Length>32?166:message.Length>16?144:120;
            var g=Begin(Width,height);
            using(var label=new Font("Microsoft YaHei UI",12,GraphicsUnit.Pixel))
            using(var body=new Font("Microsoft YaHei UI",15,FontStyle.Bold,GraphicsUnit.Pixel))
            using(var fmt=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center})
            using(var gold=new SolidBrush(Color.FromArgb(255,214,80)))
            using(var light=new SolidBrush(Color.FromArgb(244,235,213))){
                Tip.Round(g,Brushes.Wheat,0,0,Width,height,17);
                Tip.Round(g,Brushes.FloralWhite,1,1,Width-2,height-2,16);
                g.DrawString(title,label,Brushes.Sienna,15,12);
                g.DrawString(message,body,Brushes.Black,new RectangleF(14,39,272,height-80));
                for(int i=0;i<5;i++){
                    int x=14+i*55;
                    if(i==over || i==0)Tip.Round(g,i==over?light:gold,x,height-41,51,29,10);
                    g.DrawString(labels[i],label,Brushes.Black,new RectangleF(x,height-41,51,29),fmt);
                }
            }
            Present();
        }
        protected override void WndProc(ref Forms.Message m){
            if(m.Msg==0x21){m.Result=new IntPtr(3);return;}
            if(m.Msg==0x10){Hide();return;}
            if(m.Msg==0x2a3 && over!=-1){over=-1;down=-1;Paint();}
            if(m.Msg==0x200 || m.Msg==0x201 || m.Msg==0x202){
                double f=96.0/Desktop.GetDpiForWindow(Handle);
                int x=(int)((short)(long)m.LParam*f)-14,y=(int)((short)((long)m.LParam>>16)*f);
                int id=y>=height-41 && y<=height-12 && x>=0 && x<275 && x%55<51 ? x/55:-1;
                if(m.Msg==0x200){
                    Forms.Cursor.Current=id<0?Forms.Cursors.Default:Forms.Cursors.Hand;
                    if(over!=id){over=id;Desktop.WatchLeave(Handle);Paint();}
                }else if(m.Msg==0x201)down=id;
                else{bool clicked=down==id && id>=0;down=-1;if(clicked)action(minutes[id]);}
                return;
            }
            base.WndProc(ref m);
        }
    }
}
