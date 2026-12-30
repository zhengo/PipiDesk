using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Collections.Generic;
using System.Windows.Automation;

namespace DotDesk.Pilot
{
    internal sealed partial class Habits
    {
        public int Begin=540,Lunch=720,Back=780,End=1080,Dinner=1080,Resume=1140,Finish=-1;
        public int Days=62;
        public bool Clock12=false,Schedule=true;
        public string Override="", DayMode="";
        public int AltSaturday=0;
        internal static string DateKey(DateTime d){return d.ToString("yyyyMMdd",CultureInfo.InvariantCulture);}
        internal bool DayValid()
        {
            return Begin>=0 && Begin<Lunch && Lunch<Back && Back<End && End<1440
                && Back<Dinner && Dinner<Resume && Resume<1440
                && Finish>=-1 && (Finish<Begin || Finish>Resume && Finish<1440)
                && Days>=0 && Days<=127 && AltSaturday>=0 && AltSaturday<3;
        }
        internal static string Format(int t,bool half)
        {
            if(t<0)return "";
            return DateTime.Today.AddMinutes(t).ToString(half?"hh:mm tt":"HH:mm",CultureInfo.InvariantCulture);
        }
        internal static int ParseTime(string s,bool half)
        {
            DateTime parsed;
            return DateTime.TryParseExact(s.Trim().ToUpperInvariant(),half?new[]{"h:mm tt","hh:mm tt"}:new[]{"H:mm","HH:mm"},
                CultureInfo.InvariantCulture,DateTimeStyles.AllowWhiteSpaces,out parsed)?parsed.Hour*60+parsed.Minute:-2;
        }
        internal bool Workday(DateTime now)
        {
            if(now.DayOfWeek==DayOfWeek.Saturday && AltSaturday!=0)
                return (((now.Date-new DateTime(2024,1,6)).Days/7)%2==0)==(AltSaturday==1);
            return (Days&(1<<(int)now.DayOfWeek))!=0;
        }
        internal string Period(DateTime now)
        {
            if(!Schedule)return "自由";
            int m=now.Hour*60+now.Minute;
            bool today=Override==DateKey(now);
            if(today && DayMode=="休息")return "休息";
            if(m<Begin && Override==DateKey(now.AddDays(-1)) && DayMode=="加班" &&
                (Finish==-1 || m<Finish && Finish<Begin)) return "加班";
            if(!(today && (DayMode=="加班"||DayMode=="上班")) && !Workday(now))return "休息";
            if(m<Begin)return "睡眠";
            if(m>=Lunch && m<Back)return "午休";
            if(today && DayMode=="加班"){
                if(m>=Resume)return Finish>Resume && m>=Finish?"睡眠":"加班";
                if(m>=Dinner)return "晚餐";
                return "工作";
            }
            return m>=End?"睡眠":"工作";
        }
        internal static bool Working(string state){return state=="工作"||state=="加班"||state=="自由";}
    }
    internal sealed partial class Companion
    {
        internal string Period;
        internal void CheckDay()
        {
            Visit();
            string next=Routine.Period(DateTime.Now);
            if(next!=Period) {
                if(Routine.Transition && !Quiet() && Period!=null && !ChatOpen && !Speaking && !UsingMenu)Note(next=="工作"?"开始工作啦":next=="加班"?"加班开始":next=="午休"?"午休时间到啦":next=="晚餐"?"先吃晚餐吧":next=="自由"?"按需陪伴":"收工啦，明天见");
                Period=next;
            }
            bool sleep=!manual && !Habits.Working(Period) && !ChatOpen && !HasSettings && !Speaking;
            if(Motion.Sleeping!=sleep) Motion.Rest(sleep);
        }
        void Today(string mode)
        {
            var h=Routine.Clone();h.Override=Habits.DateKey(DateTime.Now);h.DayMode=mode;
            try{if(Storage!=null)Storage.WriteRoutine(h);}
            catch(Exception){Note("无法保存今日作息");return;}
            Routine=h;CheckDay();
            Note(mode=="加班"?"今天加班 · "+Habits.Format(h.Resume,h.Clock12)+" 开始":mode=="休息"?"今天已收工":"已恢复周计划");
        }
    }
    internal sealed partial class OptionsDialog
    {
        static readonly string[] clockLabels={"上班","午休开始","午休结束","正常下班","晚餐开始","加班开始","加班结束"};
        readonly TextBox[] times=new TextBox[7];
        readonly CheckBox[] week=new CheckBox[7];
        bool half;
        ComboBox dayMode,alternating;
        CheckBox schedule;
        readonly string[] choices={"按周计划","上班","加班","休息"};
        readonly string dayKey=Habits.DateKey(DateTime.Now);
        static ComboBox Pick(string[] names,int selected,string label)
        {
            var c=new ComboBox{MinWidth=125,Padding=new Thickness(6,5,6,5),ItemsSource=names,SelectedIndex=selected};
            AutomationProperties.SetName(c,label);
            return c;
        }
        static void Row(StackPanel list,string label,FrameworkElement widget)
        {
            var g=new DockPanel{Margin=new Thickness(0,6,0,6)};
            DockPanel.SetDock(widget,Dock.Right);
            AutomationProperties.SetName(widget,label);
            g.Children.Add(widget);
            g.Children.Add(new TextBlock{Text=label,VerticalAlignment=VerticalAlignment.Center,FontSize=14});
            list.Children.Add(g);
        }
        static void Info(StackPanel list,string text)
        {
            list.Children.Add(new TextBlock{Text=text,Foreground=Brushes.DimGray,TextWrapping=TextWrapping.Wrap,FontSize=12,Margin=new Thickness(0,4,0,8)});
        }
        void DayControls(Habits h)
        {
            var list=Ui<StackPanel>("DayList");
            list.Children.Clear();
            schedule=new CheckBox{IsChecked=h.Schedule};
            Row(list,"按作息工作和睡觉",schedule);
            var mode=h.Override==dayKey?Array.IndexOf(choices,h.DayMode):0;
            Row(list,"今天",dayMode=Pick(choices,Math.Max(0,mode),"今天"));
            var bar=new System.Windows.Controls.Primitives.UniformGrid{Columns=7};
            for(int i=0;i<7;i++){
                int j=(i+1)%7;
                var day=new CheckBox{Content="日一二三四五六"[j].ToString(),IsChecked=(h.Days&(1<<j))!=0,
                    Style=new Style(typeof(CheckBox)),HorizontalAlignment=HorizontalAlignment.Center};
                week[j]=day;bar.Children.Add(day);
            }
            Info(list,"每周工作日");list.Children.Add(bar);
            Row(list,"大小周",alternating=Pick(new[]{"按上方勾选","隔周六 · A","隔周六 · B"},h.AltSaturday,"大小周"));
            DateTime sat=DateTime.Today.AddDays(6-(int)DateTime.Today.DayOfWeek);
            Info(list,"隔周设置覆盖周六勾选。"+sat.ToString("M 月 d 日")+" 属于 "+((((sat-new DateTime(2024,1,6)).Days/7)%2==0)?"A":"B")+" 周。");
            half=h.Clock12;
            var format=Pick(new[]{"24 小时","12 小时"},half?1:0,"时间格式");
            Row(list,"时间格式",format);
            int[] values={h.Begin,h.Lunch,h.Back,h.End,h.Dinner,h.Resume,h.Finish};
            for(int i=0;i<times.Length;i++){
                if(i==4)Info(list,"仅加班日以晚餐开始替代正常下班。");
                var t=new TextBox {Text=Habits.Format(values[i],half),Padding=new Thickness(8,5,8,5),Width=125,MaxLength=11,
                    BorderBrush=Brushes.LightGray,FontSize=14};
                times[i]=t;Row(list,clockLabels[i],t);
            }
            Info(list,"12 小时制请填写 09:30 AM 或 06:30 PM。加班结束留空可手动收工，跨夜须在下次上班前结束。");
            format.SelectionChanged+=delegate {
                bool next=format.SelectedIndex==1;
                if(next==half)return;
                for(int i=0;i<times.Length;i++){
                    if(i==6 && String.IsNullOrWhiteSpace(times[i].Text)){values[i]=-1;continue;}
                    values[i]=Habits.ParseTime(times[i].Text,half);
                    if(values[i]<0){format.SelectedIndex=half?1:0;Fail("请先检查"+clockLabels[i]+"的时间格式。");return;}
                }
                int teaValue=String.IsNullOrWhiteSpace(tea.Text)?-1:Habits.ParseTime(tea.Text,half);
                if(teaValue< -1){format.SelectedIndex=half?1:0;Fail("请检查下午茶时间。");return;}
                tea.Text=Habits.Format(teaValue,next);
                half=next;
                for(int i=0;i<times.Length;i++)times[i].Text=Habits.Format(values[i],half);
            };
        }
        bool StoreDay(Habits h)
        {
            int[] value=new int[7];
            for(int i=0;i<times.Length;i++){
                value[i]=i==6 && String.IsNullOrWhiteSpace(times[i].Text)?-1:Habits.ParseTime(times[i].Text,half);
                if(value[i]==-2){Fail("请检查作息中的"+clockLabels[i]+"时间格式。");return false;}
            }
            h.Begin=value[0];h.Lunch=value[1];h.Back=value[2];h.End=value[3];h.Dinner=value[4];h.Resume=value[5];h.Finish=value[6];
            h.Schedule=schedule.IsChecked==true;h.Clock12=half;h.AltSaturday=alternating.SelectedIndex;h.Days=0;
            for(int i=0;i<7;i++)if(week[i].IsChecked==true)h.Days|=1<<i;
            if(dayMode.SelectedIndex>0 || h.Override==dayKey){
                h.DayMode=choices[dayMode.SelectedIndex];h.Override=dayKey;
            }
            if(!h.DayValid()){Fail("作息时间有重叠，请核对上下班、休息与加班顺序。");return false;}
            return true;
        }
    }
}
