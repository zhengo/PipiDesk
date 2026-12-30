using System;
namespace DotDesk.Pilot
{
    using D=System.Drawing;
    using Forms=System.Windows.Forms;
    using DrawingPath=System.Drawing.Drawing2D.GraphicsPath;

    // Keep native menu navigation, outside dismissal, tray semantics and keyboard support.
    internal sealed class PetMenu : Forms.ContextMenuStrip
    {
        internal sealed class InkRenderer : Forms.ToolStripProfessionalRenderer
        {
            internal readonly D.Color Paper=D.Color.FromArgb(255,253,247);
            internal float Zoom=1;
            internal string Name,State,Keys;
            internal D.Icon Pet;
            static readonly D.Color Ink=D.Color.FromArgb(48,44,40),Muted=D.Color.FromArgb(113,104,92),Rule=D.Color.FromArgb(231,225,212);
            internal int S(int x){return (int)Math.Round(x*Zoom);}
            internal DrawingPath Round(D.Rectangle r,int radius){
                var p=new DrawingPath();int d=Math.Min(S(radius*2),Math.Min(r.Width,r.Height));
                p.AddArc(r.X,r.Y,d,d,180,90);p.AddArc(r.Right-d,r.Top,d,d,270,90);
                p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.X,r.Bottom-d,d,d,90,90);p.CloseFigure();return p;
            }
            protected override void OnRenderToolStripBackground(Forms.ToolStripRenderEventArgs e){e.Graphics.Clear(Paper);}
            protected override void OnRenderToolStripBorder(Forms.ToolStripRenderEventArgs e)
            {
                var g=e.Graphics;g.SmoothingMode=D.Drawing2D.SmoothingMode.AntiAlias;
                using(var path=Round(new D.Rectangle(0,0,e.ToolStrip.Width-1,e.ToolStrip.Height-1),14))
                using(var pen=new D.Pen(Rule,Math.Max(1,Zoom)))g.DrawPath(pen,path);
            }
            protected override void OnRenderImageMargin(Forms.ToolStripRenderEventArgs e){}
            protected override void OnRenderItemImage(Forms.ToolStripItemImageRenderEventArgs e){}
            protected override void OnRenderItemCheck(Forms.ToolStripItemImageRenderEventArgs e){}
            protected override void OnRenderItemText(Forms.ToolStripItemTextRenderEventArgs e){}
            protected override void OnRenderArrow(Forms.ToolStripArrowRenderEventArgs e){}
            void Text(D.Graphics g,string value,D.Rectangle box,D.Color color,float px,bool bold=false,bool right=false,bool glyph=false){
                using(var font=new D.Font(glyph?"Segoe MDL2 Assets":"Microsoft YaHei UI",px*Zoom,bold?D.FontStyle.Bold:D.FontStyle.Regular,D.GraphicsUnit.Pixel)){
                    var flags=Forms.TextFormatFlags.NoPadding|Forms.TextFormatFlags.SingleLine|Forms.TextFormatFlags.VerticalCenter|Forms.TextFormatFlags.EndEllipsis|Forms.TextFormatFlags.NoPrefix;
                    Forms.TextRenderer.DrawText(g,value,font,box,color,flags|(right?Forms.TextFormatFlags.Right:Forms.TextFormatFlags.Left));
                }
            }
            protected override void OnRenderSeparator(Forms.ToolStripSeparatorRenderEventArgs e){
                int y=e.Item.Height/2;
                using(var pen=new D.Pen(Rule))e.Graphics.DrawLine(pen,S(12),y,e.Item.Width-S(12),y);
            }
            protected override void OnRenderMenuItemBackground(Forms.ToolStripItemRenderEventArgs e)
            {
                var g=e.Graphics;var item=(Forms.ToolStripMenuItem)e.Item;
                int w=item.Width,h=item.Height;
                bool main=item.Owner is PetMenu,hot=item.Enabled && (item.Selected||item.Pressed);
                string id=item.Name;
                g.SmoothingMode=D.Drawing2D.SmoothingMode.AntiAlias;
                if(id=="identity"){
                    g.DrawIcon(Pet,new D.Rectangle(S(10),(h-S(34))/2,S(34),S(34)));
                    Text(g,Name,new D.Rectangle(S(52),0,w-S(123),h),Ink,15,true);
                    var pill=new D.Rectangle(w-S(64),(h-S(23))/2,S(53),S(23));
                    using(var p=Round(pill,11))using(var brush=new D.SolidBrush(D.Color.FromArgb(255,237,179)))g.FillPath(brush,p);
                    Text(g,State,new D.Rectangle(w-S(49),0,S(43),h),D.Color.FromArgb(107,73,19),11.5f,true);return;
                }
                if(hot){
                    using(var p=Round(new D.Rectangle(S(3),1,w-S(6),h-2),8))
                    using(var b=new D.SolidBrush(id=="exit"?D.Color.MistyRose:D.Color.FromArgb(255,236,164)))g.FillPath(b,p);
                }
                D.Color color=!item.Enabled?D.Color.Silver:hot && id=="exit"?D.Color.Firebrick:Ink;
                if(main && id.Length!=0)
                    Text(g,id=="exit"?"\uE7E8":id,new D.Rectangle(S(14),0,S(23),h),hot?color:Muted,16,false,false,true);
                if(item.Checked)Text(g,"\uE73E",new D.Rectangle(S(11),0,S(22),h),D.Color.FromArgb(150,102,18),14,false,false,true);
                int x=main?S(43):S(33);
                Text(g,item.Text,new D.Rectangle(x,0,w-x-S(23),h),color,13.5f,item.Checked);
                if(item.HasDropDownItems){
                    using(var pen=new D.Pen(Muted,1.45f*Zoom)){
                        int t=w-S(20),mid=h/2,d=S(4);
                        g.DrawLines(pen,new[]{new D.Point(t,mid-d),new D.Point(t+d,mid),new D.Point(t,mid+d)});
                    }
                }else if(id=="\uE8F2" && Keys!="关闭"){
                    Text(g,Keys.Replace(" ",""),new D.Rectangle(S(105),0,w-S(119),h),Muted,11,false,true);
                }
            }
        }
        readonly InkRenderer skin=new InkRenderer();
        // The pet is a no-activate window. A click on the wallpaper may neither
        // deactivate the owner nor pass through the WinForms message filter.
        // Inspect only mouse buttons and Escape while a menu is on screen.
        readonly System.Windows.Threading.DispatcherTimer outside=new System.Windows.Threading.DispatcherTimer{
            Interval=TimeSpan.FromMilliseconds(16)};
        [System.Runtime.InteropServices.DllImport("user32.dll")]static extern short GetAsyncKeyState(int key);
        static bool Down(int key){return (GetAsyncKeyState(key)&0x8000)!=0;}
        static bool ContainsMenu(Forms.ToolStripDropDown list,D.Point screen){
            if(!list.Visible)return false;
            var local=list.PointToClient(screen);
            if(list.ClientRectangle.Contains(local) && (list.Region==null || list.Region.IsVisible(local)))return true;
            foreach(Forms.ToolStripItem item in list.Items){
                var sub=item as Forms.ToolStripDropDownItem;
                if(sub!=null && sub.HasDropDownItems && ContainsMenu(sub.DropDown,screen))return true;
            }
            return false;
        }
        internal void DismissOutside(D.Point position,bool escape){
            if(Visible && (escape || !ContainsMenu(this,position)))
                Close(escape?Forms.ToolStripDropDownCloseReason.Keyboard:Forms.ToolStripDropDownCloseReason.AppClicked);
        }
        protected override void Dispose(bool disposing){
            if(disposing)outside.Stop();
            base.Dispose(disposing);
        }
        internal PetMenu(){
            ShowImageMargin=false;ShowCheckMargin=false;Renderer=skin;
            ShowItemToolTips=false;AutoSize=false;AutoClose=true;
            Opened+=delegate{outside.Start();};
            Closed+=delegate{outside.Stop();};
            outside.Tick+=delegate{
                if(!Visible){outside.Stop();return;}
                bool escape=Down(27);
                if(escape || Down(1) || Down(2) || Down(4))DismissOutside(Forms.Cursor.Position,escape);
            };
        }
        void Prepare(Forms.ToolStripDropDownMenu list,bool root)
        {
            list.SuspendLayout();
            list.AutoSize=false;list.ShowImageMargin=false;list.ShowCheckMargin=false;
            list.Renderer=skin;list.BackColor=skin.Paper;
            int pad=skin.S(6),width=skin.S(root?226:166),total=2*pad;
            list.Padding=new Forms.Padding(pad);
            foreach(Forms.ToolStripItem item in list.Items){
                var sub=item as Forms.ToolStripMenuItem;
                item.AutoSize=false;item.Margin=Forms.Padding.Empty;item.Padding=Forms.Padding.Empty;
                int height=skin.S(sub==null?9:item.Name=="identity"?48:34);
                item.Size=new D.Size(width-pad*2,height);total+=height;
                if(sub!=null && sub.HasDropDownItems)Prepare((Forms.ToolStripDropDownMenu)sub.DropDown,false);
            }
            list.Size=new D.Size(width,total);list.ResumeLayout(true);
            using(var path=skin.Round(new D.Rectangle(0,0,list.Width,list.Height),14)){
                list.Region=new D.Region(path);
            }
        }
        internal void UpdateTheme(uint dpi,string nick,string period,string shortcut,D.Icon icon)
        {
            float max=Forms.Screen.FromPoint(Forms.Cursor.Position).WorkingArea.Height/473f;
            skin.Zoom=Math.Max(.85f,Math.Min(dpi/96f,max));
            skin.Name=nick;skin.State=period??"工作";skin.Keys=shortcut;skin.Pet=icon;
            Items[0].Text=nick+" · "+skin.State;
            Prepare(this,true);
        }
    }
}
