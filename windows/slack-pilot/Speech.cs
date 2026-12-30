using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Interop;
using Screen=System.Windows.Forms.Screen;

namespace DotDesk.Pilot
{
    internal sealed class Shortcut : IDisposable
    {
        [DllImport("user32.dll",SetLastError=true)] static extern bool RegisterHotKey(IntPtr h,int id,uint mods,uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h,int id);
        readonly IntPtr handle;
        internal int Id {get;private set;}
        internal int Value {get;private set;}
        internal Shortcut(IntPtr h){handle=h;}
        internal static string Label(int key)
        {
            if(key==0) return "关闭";
            return new[]{"Alt + Shift + ","Ctrl + Alt + ","Ctrl + Shift + "}[(key-1)/26]+(char)('A'+(key-1)%26);
        }
        internal bool Set(int key)
        {
            if(key<0 || key>78) return false;
            if(key==Value)return true;
            int next=Id==4711?4712:4711;
            uint[] mods={5,3,6};
            if(key!=0 && !RegisterHotKey(handle,next,mods[(key-1)/26]|0x4000,(uint)(65+(key-1)%26))) return false;
            if(Id!=0)UnregisterHotKey(handle,Id);
            Id=key==0?0:next;
            Value=key;
            return true;
        }
        public void Dispose(){Set(0);}
    }

    internal sealed class Speech : Window
    {
        readonly Companion pet;
        readonly DispatcherTimer timer=new DispatcherTimer();
        readonly Border card=new Border {CornerRadius=new CornerRadius(18),Padding=new Thickness(16,10,13,13),BorderThickness=new Thickness(1)};
        readonly TextBlock title=new TextBlock {FontSize=12,Foreground=Brushes.DimGray,VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
        readonly TextBlock text=new TextBlock {TextWrapping=TextWrapping.Wrap,FontSize=15,LineHeight=23,Foreground=Brushes.Black};
        readonly ScrollViewer scroll=new ScrollViewer {MaxHeight=170,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(0,7,0,0)};
        readonly StackPanel actions=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        readonly System.Windows.Shapes.Path tail=new System.Windows.Shapes.Path {Data=Geometry.Parse("M0 0 L13 13 L24 0 Z"),VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(21,0,21,0)};
        internal string Recent="",Source="";
        internal bool Unread,Waiting;
        internal string Body {get{return text.Text;}}
        bool locked,disposed;
        int ticks,remaining;
        Button freeze,copy;
        readonly DockPanel header=new DockPanel();
        internal Speech(Companion owner)
        {
            pet=owner;
            Title="PipiDesk · 气泡";ShowInTaskbar=false;ShowActivated=false;
            WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;AllowsTransparency=true;
            Background=Brushes.Transparent;FontFamily=new FontFamily("Microsoft YaHei UI");FontSize=13;
            Width=304;SizeToContent=SizeToContent.Height;WindowStartupLocation=WindowStartupLocation.Manual;
            var grid=new Grid();Content=grid;grid.Children.Add(card);grid.Children.Add(tail);
            card.Margin=new Thickness(0,0,0,11);
            var body=new StackPanel();card.Child=body;
            body.Children.Add(header);body.Children.Add(scroll);body.Children.Add(actions);
            scroll.Content=text;
            var close=Command("×",delegate {Dismiss(true);}); close.FontSize=18;close.ToolTip="关闭气泡";
            DockPanel.SetDock(close,Dock.Right);header.Children.Add(close);
            freeze=Command("固定",delegate {locked=!locked;freeze.Content=locked?"取消固定":"固定"; MarkRead();});
            DockPanel.SetDock(freeze,Dock.Right);header.Children.Add(freeze);
            header.Children.Add(title);
            timer.Interval=TimeSpan.FromMilliseconds(500);
            timer.Tick+=delegate {
                if(Waiting){text.Text="正在查收"+new string('·',++ticks%3+1);return;}
                if(!locked && !IsMouseOver && --remaining<=0)Dismiss(false);
            };
            MouseEnter+=delegate {if(!Waiting)MarkRead();};
            text.MouseLeftButtonDown+=delegate(object s,MouseButtonEventArgs e){if(e.ClickCount==2 && !Waiting && Recent.Length>0){e.Handled=true;Reply();}};
            PreviewKeyDown+=delegate(object s,KeyEventArgs e){if(e.Key==Key.Escape){Dismiss(true);e.Handled=true;}};
            Closing+=delegate(object s,System.ComponentModel.CancelEventArgs e){if(!disposed){e.Cancel=true;Dismiss(true);}};
            SizeChanged+=delegate{Position();};
        }
        internal static Button Command(string label,Action click)
        {
            var b=new Button {Content=label,Padding=new Thickness(6,2,6,2),BorderThickness=new Thickness(0),
                Background=Brushes.Transparent,Foreground=Brushes.DarkSlateGray,Cursor=Cursors.Hand,MinWidth=28,MinHeight=26};
            b.Click+=delegate{click();};
            return b;
        }
        void MarkRead(){Unread=false;pet.Badge(false);}
        void Reply(){Dismiss(true);pet.Chat.Show(true);}
        internal void Arrive(string origin,string content)
        {
            pet.HideReminder();Source=origin;Recent=content;Unread=true;pet.Badge(true);
            if(Waiting)Dismiss(false);
            if(!pet.Quiet() && pet.Prefs.Popup && pet.Settings==null && pet.VisiblePet) OpenLast(false);
        }
        internal void OpenLast(bool explicitOpen)
        {
            if(Recent.Length==0)return;
            if(explicitOpen) MarkRead();
            ShowCard(Source,Recent,false);
            copy=Command("复制",delegate{
                try{Clipboard.SetText(Recent);copy.Content="已复制";MarkRead();}
                catch(ExternalException){copy.Content="复制失败";}
            });
            actions.Children.Add(copy);
            if(Recent.Length>140) actions.Children.Add(Command("展开",delegate{
                scroll.MaxHeight=scroll.MaxHeight>170?170:340;UpdateLayout();Position();
            }));
            actions.Children.Add(Command("回复 ↗",Reply));
            UpdateLayout();Position();
        }
        internal void WaitForReply(){if(!pet.Quiet() && !IsVisible && pet.VisiblePet && pet.Settings==null && pet.Prefs.Popup) ShowCard("Slack · 等待中","正在查收·",true);}
        internal void StopWaiting(){if(Waiting)Dismiss(false);}
        void ShowCard(string label,string value,bool wait)
        {
            Waiting=wait; locked=false;freeze.Content="固定";freeze.Visibility=wait?Visibility.Collapsed:Visibility.Visible;
            actions.Children.Clear();title.Text=label;text.Text=value;scroll.MaxHeight=170;scroll.ScrollToTop();
            Width=wait?182:322;Topmost=pet.Prefs.OnTop;
            card.Background=tail.Fill=new SolidColorBrush(wait?Color.FromRgb(255,254,248):Color.FromRgb(255,241,182));
            card.BorderBrush=new SolidColorBrush(Color.FromRgb(233,209,132));
            remaining=Math.Max(24,Math.Min(120,value.Length/2));timer.Start();
            Opacity=0;if(!IsVisible) Show();UpdateLayout();Position();Opacity=1;
        }
        bool placing;
        internal void Position()
        {
            if(!IsVisible || placing || pet.Anchor==IntPtr.Zero)return;
            placing=true;
            try {
                var h=new WindowInteropHelper(this).Handle;
                var p=Desktop.Rect(pet.Anchor);
                var work=Screen.FromHandle(pet.Anchor).WorkingArea;
                MaxHeight=Math.Max(120,(work.Height-20)*96.0/Desktop.GetDpiForWindow(h));
                UpdateLayout();
                var r=Desktop.Rect(h);
                int x=p.Left+(p.Width-r.Width)/2,y=p.Top-r.Height-7;
                if(y<work.Top)y=p.Bottom+7;
                var at=Desktop.Constrain(new System.Drawing.Point(x,y),r.Size,work);
                var composer=pet.Chat.View;
                if(pet.Chat.Expanded){
                    var c=Desktop.Rect(new WindowInteropHelper(composer).Handle);
                    if(c.IntersectsWith(new System.Drawing.Rectangle(at,r.Size))){
                        at=Desktop.Constrain(new System.Drawing.Point(p.Left+(p.Width/2)<c.Left?p.Left:c.Left,
                            c.Top-r.Height-8>=work.Top?c.Top-r.Height-8:c.Bottom+8),r.Size,work);
                    }
                }
                tail.Visibility=at.Y<p.Top?Visibility.Visible:Visibility.Hidden;
                tail.HorizontalAlignment=HorizontalAlignment.Left;
                tail.Margin=new Thickness(Math.Max(12,Math.Min(Width-36,(p.Left+p.Width/2-at.X)*96.0/Desktop.GetDpiForWindow(h)-12)),0,0,0);
                Desktop.Move(h,at);
            } finally {placing=false;}
        }
        internal void Dismiss(bool read)
        {
            if(read && !Waiting) MarkRead();
            Waiting=false;timer.Stop();if(IsVisible) Hide();
        }
        internal void Clear()
        {
            Dismiss(false);MarkRead();Recent=Source=text.Text=title.Text="";
        }
        internal void Shutdown(){disposed=true;Clear();Close();}
    }
}
