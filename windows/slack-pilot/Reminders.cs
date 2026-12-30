using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Forms=System.Windows.Forms;

namespace DotDesk.Pilot
{
    internal sealed partial class Habits
    {
        public int Water=60,Walk=90,LookAway=45,Stretch=120,Wrist=0,Tea=930;
        public bool Transition=true;
        internal int[] Minutes(){return new[]{Water,Walk,LookAway,Stretch,Wrist};}
        internal bool RemindersValid(){return !Array.Exists(Minutes(),x=>x<0||x>600) && Tea>=-1 && Tea<1440;}
    }

    internal sealed class Reminders
    {
        internal static readonly string[] Topics={"喝水","起来走走","看看远处","伸展身体","放松手腕"};
        // The first five persisted action indices must stay compatible with 0.14.1.
        internal static readonly string[] Actions={Topics[0],Topics[1],Topics[2],Topics[3],"下午茶",Topics[4]};
        internal static readonly string[] Labels={"喝水","走动","远眺","伸展","下午茶","手腕放松"};
        static readonly int Tea=Topics.Length,Temporary=Tea+1;
        readonly double[] elapsed=new double[Topics.Length];
        readonly DateTime[] later=new DateTime[Temporary+1];
        DateTime last;
        string teaDate="";
        internal bool Snoozed;
        static string Name(int i){return i==Tea?"下午茶":i==Temporary?"临时提醒到时间啦":Topics[i];}
        internal void Later(DateTime now,int mins,string message){
            for(int i=0;i<later.Length;i++)if(message.Contains(Name(i)))later[i]=now.AddMinutes(mins);
        }
        internal string Advance(Habits h,DateTime now,bool quiet,bool hold){
            Snoozed=false;
            var delta=(now-last).TotalSeconds;last=now;
            if(quiet || delta<0 || delta>45){
                for(int i=0;i<later.Length;i++)if(now>=later[i])later[i]=DateTime.MinValue;
                return null;
            }
            var minutes=h.Minutes();bool due=false;
            for(int i=0;i<Reminders.Topics.Length;i++){
                elapsed[i]=minutes[i]==0 || later[i]!=DateTime.MinValue?0:elapsed[i]+delta;
                if(minutes[i]>0 && elapsed[i]>=minutes[i]*60)due=true;
            }
            string day=Habits.DateKey(now);
            bool tea=h.Tea>=0 && h.Tea==now.Hour*60+now.Minute && teaDate!=day;
            if(hold)return null;
            if(later[Temporary]!=DateTime.MinValue && later[Temporary]<=now){later[Temporary]=DateTime.MinValue;return Name(Temporary);}
            for(int i=0;i<Temporary;i++)if(later[i]!=DateTime.MinValue && later[i]<=now)Snoozed=true;
            if(!due && !tea && !Snoozed)return null;
            string line="";
            for(int i=0;i<Temporary;i++){
                if(later[i]!=DateTime.MinValue){if(now<later[i])continue;later[i]=DateTime.MinValue;}
                else if(i==Tea?!tea:minutes[i]==0 || elapsed[i]+Math.Min(120,minutes[i]*6)<minutes[i]*60)continue;
                if(i==Tea)teaDate=day;else elapsed[i]=0;
                line+=(line.Length>0?"、":"")+Name(i);
            }
            return line.Length==0?null:line;
        }
    }

    internal sealed partial class OptionsDialog
    {
        readonly TextBox[] minutes=new TextBox[Reminders.Topics.Length];
        TextBox tea;
        CheckBox transition;
        void ReminderControls(Habits h)
        {
            var list=Ui<StackPanel>("ReminderList");list.Children.Clear();
            Info(list,"只在工作或加班期间计时。单位为分钟，填 0 关闭单项提醒。");
            for(int i=0;i<Reminders.Topics.Length;i++) {
                var edit=new TextBox {Text=h.Minutes()[i].ToString(),Width=80,MaxLength=3,Padding=new Thickness(8,5,8,5)};
                Row(list,Reminders.Topics[i],minutes[i]=edit);
            }
            Row(list,"作息切换提示",transition=new CheckBox{IsChecked=h.Transition});
            Row(list,"下午茶",tea=new TextBox {Text=Habits.Format(h.Tea,h.Clock12),Width=125,MaxLength=11,Padding=new Thickness(8,5,8,5)});
            Info(list,"下午茶留空可关闭。全屏、专注、锁屏和休息时间暂停提醒。在「我的」开启本地记录后，会根据连续计时和跳过情况变换提醒。");
        }
        bool StoreReminders(Habits h)
        {
            int[] m=new int[minutes.Length];
            for(int i=0;i<Reminders.Topics.Length;i++)if(!int.TryParse(minutes[i].Text,out m[i]) || m[i]<0 || m[i]>600){Fail("请填写 0 到 600 之间的整数分钟。");return false;}
            h.Water=m[0];h.Walk=m[1];h.LookAway=m[2];h.Stretch=m[3];h.Wrist=m[4];h.Transition=transition.IsChecked==true;
            h.Tea=String.IsNullOrWhiteSpace(tea.Text)?-1:Habits.ParseTime(tea.Text,h.Clock12);
            if(h.Tea< -1){Fail("请检查下午茶时间格式。");return false;}
            return true;
        }
    }

    internal sealed partial class Companion
    {
        Reminders reminders=new Reminders();
        readonly DispatcherTimer endNotice=new DispatcherTimer{Interval=TimeSpan.FromSeconds(22)};
        internal ReminderWindow Notice;
        DateTime greeted;
        string currentReminder;
        DateTime focusEnd,temporary;
        volatile bool locked;
        [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")]static extern IntPtr GetDesktopWindow();
        internal bool Quiet()
        {
            if((Worker!=null?Worker.Silent:Silent) || !VisiblePet)return true;
            var f=GetForegroundWindow();
            if(f==IntPtr.Zero || f==GetShellWindow() || f==GetDesktopWindow())return false;
            var r=Desktop.Rect(f);
            return r.Contains(Forms.Screen.FromHandle(f).Bounds);
        }
        void SessionChanged(object sender,SessionSwitchEventArgs e)
        {
            if(e.Reason==SessionSwitchReason.SessionLock || e.Reason==SessionSwitchReason.RemoteDisconnect)locked=true;
            if(e.Reason==SessionSwitchReason.SessionUnlock || e.Reason==SessionSwitchReason.RemoteConnect)locked=false;
            Dispatcher.BeginInvoke(new Action(delegate{
                if(locked){HideReminder();if(Link!=null)Link.Command("mute");else if(Speaking)Bubble.Dismiss(false);}
                else if(Link!=null)Link.Command("sync");
            }));
        }
        void InstallReminders()
        {

            var focus=new Forms.ToolStripMenuItem("专注模式");
            foreach(int n in new[]{30,60,120,0}){
                int m=n;
                focus.DropDownItems.Add(n==0?"结束专注":n+" 分钟",null,delegate{
                    focusEnd=DateTime.Now.AddMinutes(m); HideReminder();
                    Note(m==0?"已结束专注":"已暂停提醒 "+m+" 分钟");
                });
            }
            var quick=new Forms.ToolStripMenuItem("临时提醒");
            foreach(int n in new[]{5,10,30,60,0}){
                int m=n;
                quick.DropDownItems.Add(n==0?"取消提醒":n+" 分钟后",null,delegate{
                    temporary=m==0?DateTime.MinValue:DateTime.Now.AddMinutes(m);
                    Note(m==0?"已取消提醒":"将在 "+m+" 分钟后提醒");
                });
            }
            menu.Opening+=delegate{focus.Text=focusEnd>DateTime.Now?"专注至 "+Habits.Format(focusEnd.Hour*60+focusEnd.Minute,Routine.Clock12):"专注模式";};
            focus.Name="\uE708";quick.Name="\uE916";menu.Items.Add(focus);menu.Items.Add(quick);

        }
        void ReminderTick()
        {
            var now=DateTime.Now;
            bool idle=Routine.Track && Away(),rest=!Habits.Working(Period);
            bool quiet=Quiet() || rest || idle;
            if(Link!=null)Link.SyncFocus();
            rhythm.Tick(now,!quiet,rest || locked || idle);
            bool busy=UsingMenu || ChatOpen || HasSettings || Speaking;
            if(quiet || busy)HideReminder();
            string message=reminders.Advance(Routine,now,quiet,busy||Notice!=null && Notice.IsVisible);
            if(temporary!=DateTime.MinValue && temporary<=now && !busy){
                if(!quiet && (now-temporary).TotalSeconds<90)message=message??"临时提醒到时间啦";
                temporary=DateTime.MinValue;
            }
            if(message!=null)ShowReminder(message);
        }
        internal void HideReminder(){endNotice.Stop();if(Notice!=null && Notice.IsVisible)Notice.Hide();}
        internal void ShowReminder(string message)
        {
            if(!IsVisible || ended)return;
            if(Notice==null)Notice=new ReminderWindow(delegate(int minutes){
                HideReminder();
                var now=DateTime.Now;
                rhythm.Respond(now,currentReminder,minutes);
                if(minutes==0){if(Routine.Track)Earn(true);Motion.Reaction("♥");}
                else if(minutes>0){
                    reminders.Later(now,minutes,currentReminder);
                    if(!currentReminder.Contains("临时提醒"))
                        hint.Snooze(Handle,ReminderVoice.AfterDelay(now,rhythm.Delays(now)),minutes,Prefs.OnTop);
                }
            });
            hint.Dismiss();currentReminder=message;
            string words=rhythm.Phrase(message,reminders.Snoozed);
            if(!message.Contains("临时提醒") && !reminders.Snoozed && greeted!=DateTime.Today){
                words=ReminderVoice.First(DateTime.Today,message);
                greeted=DateTime.Today;
            }
            Notice.Open(Handle,Routine.Name,words,Prefs.OnTop);
            endNotice.Stop();endNotice.Start();
            Motion.Reaction(message.Contains("喝水")?"☕":"♪");
        }
    }
}
