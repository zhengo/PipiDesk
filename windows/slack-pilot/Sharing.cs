using System;
using System.IO;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Runtime.InteropServices;
namespace DotDesk.Pilot
{
    internal sealed class Poster
    {
        internal static readonly string[] Tones={"#EAE9E2","#FFEBAB","#FFCF42","#F5A11B","#CB5E14","#863809"};
        internal static readonly string[] Greens={"#EAE9E2","#DCF3E6","#A9E1C5","#64C499","#218360","#07513E"};
        internal static int ChoiceLevel(int done,int skip){
            if(done+skip==0)return 0;
            return 1+4*done/(done+skip);
        }
        internal static int Shade(DayRow day,int hour,bool health){
            if(day==null)return 0;
            if(!health)return Level(hour<0?day.Seconds:day.Hours[hour],hour>=0);
            if(hour<0)return ChoiceLevel(day.Done,day.Skip);
            return day.Completed==null?0:ChoiceLevel(day.Completed[hour],day.Skipped[hour]);
        }
        bool health;
        string[] palette{get{return health?Greens:Tones;}}
        const string Ink="#26251F",Muted="#716F64",Gold="#FFCD31";
        DrawingContext g;
        static SolidColorBrush Paint(string hex){return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));}
        void Box(double x,double y,double w,double h,double r,string c){
            g.DrawRoundedRectangle(Paint(c),null,new Rect(x,y,w,h),r,r);
        }
        void Text(string s,double x,double y,double size,string c=Ink,bool bold=false,double width=0,bool center=false){
            var f=new Typeface(new FontFamily("Segoe UI, Microsoft YaHei UI"),FontStyles.Normal,bold?FontWeights.Bold:FontWeights.Normal,FontStretches.Normal);
            var t=new FormattedText(s,CultureInfo.GetCultureInfo("zh-CN"),FlowDirection.LeftToRight,f,size,Paint(c),1.0);
            if(width>0){t.MaxTextWidth=width;t.LineHeight=size*1.52;}
            g.DrawText(t,new Point(center?x-t.Width/2:x,y));
        }
        internal static int Level(int n,bool hour){
            if(n<=0)return 0;
            int interval=hour?720:7200;
            return Math.Min(5,n/interval+1);
        }
        void Cell(Digest data,DateTime date,int hour,int x,int y,int size){
            DayRow day;
            data.Values.TryGetValue(date,out day);
            Box(x,y,size,size,size*.19,palette[Shade(day,hour,health)]);
        }
        void Week(Digest d){
            for(int j=0;j<24;j++){
                if(j%3==0 || j==23)Text(j.ToString("00"),139+36*j,579,21,Muted,false,0,true);
                for(int i=0;i<7;i++){
                    if(j==0)Text("一二三四五六日"[i].ToString(),84,617+i*41,22,Muted);
                    Cell(d,d.Start.AddDays(i),j,124+j*36,618+i*41,30);
                }
            }
        }
        void Month(Digest d){
            int offset=((int)d.Start.DayOfWeek+6)%7;
            int count=(d.End-d.Start).Days;
            for(int j=0;j<7;j++)Text("一二三四五六日"[j].ToString(),124+j*65,569,21,Muted,false,0,true);
            for(int i=0;i<count;i++){
                var date=d.Start.AddDays(i);
                int x=101+(i+offset)%7*65,y=597+(i+offset)/7*51;
                Cell(d,date,-1,x,y,45);
                DayRow row;
                Text((i+1).ToString(),x+22,y+7,21,d.Values.TryGetValue(date,out row) && Shade(row,-1,health)>=4?"#FFFFFF":Ink,true,0,true);
            }
            Box(600,590,1,286,0,"#E5E2D9");
            if(health){
                Text("确认完成",657,605,25,Muted);
                Text(d.Done+" 次",654,646,41,Ink,true);
                Text("确认休息",657,745,25,Muted);
                Text(d.Breaks+" 次",654,784,41,Ink,true);
                return;
            }
            Text("每天平均计时",657,605,25,Muted);
            int avg=d.Days==0?0:d.Seconds/d.Days;
            Text((avg/3600)+" 时 "+(avg/60%60)+" 分",654,646,41,Ink,true);
            Text("最长连续计时",657,745,25,Muted);
            Text((d.Best/60)+" 分钟",654,784,41,Ink,true);
        }
        void Year(Digest d){
            for(int half=0;half<2;half++){
                DateTime start=d.Start.AddMonths(6*half),end=start.AddMonths(6),first=Digest.First(start,0);
                int y=597+half*177;
                for(int i=0;i<7;i+=3)Text("一二三四五六日"[i].ToString(),95,y+i*19-6,18,Muted);
                for(int i=0;i<6;i++){
                    var month=start.AddMonths(i);
                    Text(month.Month+"月",155+(month-first).Days/7*30,y-31,18,Muted);
                }
                for(DateTime day=start;day<end;day=day.AddDays(1)){
                    int n=(day-first).Days;
                    Cell(d,day,-1,155+n/7*30,y+n%7*19,16);
                }
            }
        }
        void Stat(int x,string key,int value){
            Text(key,x,1035,26,Muted);
            Text(value.ToString("N0",CultureInfo.InvariantCulture),x-2,1067,60,Ink,true);
        }
        internal BitmapSource Render(Digest d,bool sample=false,bool safe=false,bool habits=true){
            health=habits;
            bool hourly=d.Mode==0 && !safe && (!health || d.HourlyChoices);
            var visual=new DrawingVisual();
            using(g=visual.RenderOpen()){
                Box(0,0,1080,1440,0,"#F7F5EB");
                for(int i=0;i<4;i++)Box(68+22*(i%2),67+i/2*22,18,18,4,palette[new[]{2,4,3,1}[i]]);
                Text("PipiDesk",127,52,42,Ink,true);
                Text((health?"健康习惯":"工作强度")+d.Label,347,65,28,Ink,true);
                if(sample)Text("演示数据",861,67,26,Muted);
                Text(d.Range,68,136,29,Muted);
                int mins=d.Seconds/60;
                if(health){
                    Text("已回应提醒的完成率",67,213,37,Ink,true);
                    Text(d.Completion,60,260,113,Greens[5],true);
                    Text(safe?"按主动回应统计 · 延后不计入":"点完成 "+d.Done+" 次   /   共回应 "+(d.Done+d.Skip)+" 次",69,421,27,Muted);
                }else{
                Text("估算累计工作时间",67,221,37,Ink,true);
                string metric=mins<60?mins==0 && d.Seconds>0?"<1":mins.ToString():(mins/60d).ToString("0.0",CultureInfo.InvariantCulture);
                Text(metric,58,253,121,Ink,true);
                Text(mins<60?"分钟":"小时",metric.Length*70+62,339,35,Ink,true);
                Text("共记录 "+d.Days+" 天 · 中间可能休息过",69,421,27,Muted);
                }
                g.DrawEllipse(Paint("#EBE6D4"),null,new Point(847,452),131,13);
                var pet=new Character();var size=new Size(307,305);
                pet.Measure(size);pet.Arrange(new Rect(size));pet.UpdateLayout();
                g.DrawRectangle(new VisualBrush(pet){Stretch=Stretch.Uniform},null,new Rect(693,166,307,305));
                Box(52,499,976,492,36,"#FFFFFF");
                Text(health?"给自己留点时间":"看看哪会儿最忙",86,519,32,Ink,true);
                Text("每格  /  "+(hourly?"1 小时":"1 天"),813,526,24,Muted);
                if(d.Mode==0 && !hourly){
                    for(int i=0;i<7;i++){
                        Cell(d,d.Start.AddDays(i),-1,102+i*128,650,103);
                        Text("周"+"一二三四五六日"[i],153+i*128,779,28,Muted,false,0,true);
                    }
                }else if(d.Mode==0)Week(d);else if(d.Mode==1)Month(d);else Year(d);
                Box(89,935,20,20,5,palette[0]);Text(health?"无回应":"无计时",120,928,22,Muted);
                Text(health?"越深，完成率越高":hourly?"每 12 分钟加深一档":"每 2 小时加深一档",248,928,22,Muted);
                Text(health?"0%":"短",659,928,22,Muted);
                for(int i=1;i<=5;i++)Box(678+i*33,933,24,24,5,palette[i]);
                Text(health?"100%":"长",892,928,22,Muted);
                if(health){
                    for(int i=0;i<Reminders.Labels.Length;i++){
                        int x=130+i*164;
                        Text(Reminders.Labels[i],x,1030,25,Muted,false,0,true);
                        Text(d.Actions[i].ToString(),x,1068,44,Ink,true,0,true);
                    }
                }else{
                    Stat(79,"完成提醒",d.Done);
                    if(safe){Stat(395,"休息打卡",d.Breaks);Stat(713,"喝水打卡",d.Actions[0]);}
                    else{Stat(395,"延后",d.Later);Stat(713,"跳过",d.Skip);}
                    Box(341,1041,2,85,0,"#E5E0CF");Box(656,1041,2,85,0,"#E5E0CF");
                }
                Box(54,1176,972,164,31,health?Greens[1]:"#FFE8A0");
                Text(health?d.Title:"给忙碌的一天留点空",86,1192,34,Ink,true);
                Text(!health?"找一找常有深色格子的时段，下次忙到这里，记得起身走一走。":safe?"日子有忙有闲。谢谢自己，在忙碌中也记得停一停。":d.Story,87,1246,25,Ink,false,900);
                Text("PipiDesk    /    我的桌面伙伴",68,1372,23,Ink,true);
                Text("本地统计 · 仅供回顾",779,1373,22,Muted);
            }
            var bmp=new RenderTargetBitmap(1080,1440,96,96,PixelFormats.Pbgra32);
            bmp.Render(visual);bmp.Freeze();return bmp;
        }
        internal static void Save(BitmapSource bitmap,string file){
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using(var s=File.Create(file))encoder.Save(s);
        }
    }

    internal sealed partial class OptionsDialog
    {
        CheckBox tracking;
        internal bool Erasing;
        bool loadedReport;
        int mode;
        DateTime period=DateTime.Today;
        StackPanel list;
        internal void GoToReport(){
            Ui<TabControl>("Pages").SelectedIndex=4;
            if(!loadedReport)ReportPage();
            View.UpdateLayout();
            IntPtr handle=new System.Windows.Interop.WindowInteropHelper(View).Handle;
            if(handle!=IntPtr.Zero){
                var area=System.Windows.Forms.Screen.FromHandle(handle).WorkingArea;
                var rect=Desktop.Rect(handle);
                Desktop.Move(handle,Desktop.Constrain(rect.Location,rect.Size,area));
            }
        }
        void ReportControls(Habits h){
            if(tracking!=null){tracking.IsChecked=h.Track;Erasing=false;tracking.IsEnabled=true;return;}
            list=Ui<StackPanel>("ReportList");
            tracking=new CheckBox{IsChecked=h.Track};
            Ui<TabControl>("Pages").SelectionChanged+=delegate{
                if(Ui<TabControl>("Pages").SelectedIndex==4 && !loadedReport)ReportPage();
            };
        }
        static Button ActionButton(string text,Action fn,bool primary=false){
            var b=new Button{Content=text,Padding=new Thickness(12,7,12,7),Margin=new Thickness(0,2,5,2),
                Background=new SolidColorBrush(primary?Color.FromRgb(255,207,55):Color.FromRgb(245,244,238))};
            b.Click+=delegate{fn();};return b;
        }
        internal static Digest Sample(int mode){
            var rows=new SortedDictionary<DateTime,DayRow>();
            var rnd=new Random(225);
            for(var date=new DateTime(2026,1,1);date.Year==2026;date=date.AddDays(1)){
                if(date.DayOfWeek==DayOfWeek.Sunday || (date.DayOfWeek==DayOfWeek.Saturday && rnd.Next(5)>0) || rnd.Next(12)==0)continue;
                var r=new DayRow();rows.Add(date,r);
                int stop=rnd.Next(16,22);
                for(int h=9;h<=stop;h++){
                    if(h==12 || h==18)continue;
                    int minutes=rnd.Next(20,61);
                    if(h==9 || h==13)minutes/=2;
                    r.Seconds+=(r.Hours[h]=minutes*60);
                }
                r.Best=rnd.Next(30,87)*60;r.Blocks=r.Seconds/2000;
                for(int h=9;h<=stop;h++){
                    if(r.Hours[h]==0)continue;
                    int count=rnd.Next(1,4);
                    for(int k=0;k<count;k++){
                        bool done=rnd.Next(10)<(h==15?4:8);
                        r.RecordChoice(h,done);
                        if(!done){r.Skip++;continue;}
                        int action=h==15 && k==0?4:rnd.Next(5);
                        if(action==4 && h!=15)action=5;
                        r.Done++;r.Actions[action]++;
                        if(action!=0)r.Breaks++;
                    }
                }
                r.Later=rnd.Next(0,3);
            }
            return new Digest(rows,new DateTime(2026,11,18),mode);
        }
        void Preview(Digest data,bool sample){
            var win=new Window{Title="预览分享图",Owner=View,ShowInTaskbar=false,WindowStartupLocation=WindowStartupLocation.CenterOwner,
                Width=474,Height=775,MinWidth=290,MinHeight=320,Background=Brushes.White,FontFamily=View.FontFamily,Resources=View.Resources,
                MaxHeight=Math.Max(330,View.MaxHeight)};
            var grid=new DockPanel{Margin=new Thickness(14)};
            var controls=new StackPanel{Margin=new Thickness(0,10,0,0)};
            DockPanel.SetDock(controls,Dock.Bottom);grid.Children.Add(controls);
            var picture=new Image{Stretch=Stretch.Uniform};
            RenderOptions.SetBitmapScalingMode(picture,BitmapScalingMode.HighQuality);grid.Children.Add(picture);
            var safe=new CheckBox{IsChecked=!sample};
            Row(controls,"精简分享 · 隐藏小时分布和跳过次数",safe);
            var note=new TextBlock{TextWrapping=TextWrapping.Wrap,FontSize=12,Foreground=Brushes.DimGray,Margin=new Thickness(0,2,0,6)};
            controls.Children.Add(note);
            Action draw=delegate{
                picture.Source=new Poster().Render(data,sample,safe.IsChecked==true,healthMode);
                note.Text=safe.IsChecked==true?"保留日期、每日颜色和汇总，可能透露习惯。请检查后分享。":"完整图可能透露作息和提醒习惯，请确认后再分享。";
            };
            safe.Checked+=delegate{draw();};safe.Unchecked+=delegate{draw();};draw();
            var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
            actions.Children.Add(ActionButton("返回",delegate{win.Close();}));
            actions.Children.Add(ActionButton("保存 PNG",delegate{
                var dialog=new Microsoft.Win32.SaveFileDialog{Title="保存分享图",Filter="PNG 图片|*.png",DefaultExt=".png",
                    FileName="PipiDesk-"+(healthMode?"健康习惯-":"工作强度-")+(sample?"示例-":"")+data.Label+"-"+data.Start.ToString("yyyyMMdd")+(safe.IsChecked==true?"-精简":"")+".png"};
                if(dialog.ShowDialog(win)!=true)return;
                try{Poster.Save((BitmapSource)picture.Source,dialog.FileName);note.Text="图片已保存到本机。";}
                catch{note.Text="保存失败，请检查文件名或另选位置。";}
            },true));
            controls.Children.Add(actions);
            win.Content=grid;win.ShowDialog();
        }
    }
}
