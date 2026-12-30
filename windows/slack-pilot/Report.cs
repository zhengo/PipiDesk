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
    internal sealed partial class Habits {public bool Track=false;}

    // The original 160-byte day stays readable by 0.14.1. Only aggregate counts go into the optional companion file.
    internal sealed class DayRow
    {
        internal int Seconds,Blocks,Best,Done,Skip,Later,Miss,Breaks,Streak;
        internal readonly int[] Actions=new int[Reminders.Actions.Length],Hours=new int[24];
        internal int[] Completed,Skipped;
        internal bool HasHourly {
            get {return Done+Skip==0 || Completed!=null;}
        }
        internal void RecordChoice(int hour,bool complete){
            if(Completed==null){
                if(Done+Skip>0)return; // No reconstruction of a partially tracked day.
                Completed=new int[24];Skipped=new int[24];
            }
            (complete?Completed:Skipped)[hour]++;
        }
        internal void Write(BinaryWriter w){
            foreach(int n in new[]{Seconds,Blocks,Best,Done,Skip,Later,Miss,Breaks,Streak})w.Write(n);
            for(int i=0;i<5;i++)w.Write(Actions[i]);
            foreach(int n in Hours)w.Write(n);
        }
        internal static int Count(BinaryReader r){
            int n=r.ReadInt32();if(n<0 || n>100000)throw new InvalidDataException();return n;
        }
        internal static DayRow Read(BinaryReader r){
            var d=new DayRow{Seconds=Count(r),Blocks=Count(r),Best=Count(r),Done=Count(r),Skip=Count(r),
                Later=Count(r),Miss=Count(r),Breaks=Count(r),Streak=Count(r)};
            for(int i=0;i<5;i++)d.Actions[i]=Count(r);
            int total=0;
            for(int i=0;i<24;i++){total+=d.Hours[i]=Count(r);if(d.Hours[i]>3600)throw new InvalidDataException();}
            if(total!=d.Seconds || d.Seconds>86400 || d.Blocks>58 || d.Best>86400 || d.Breaks>d.Done)throw new InvalidDataException();
            return d;
        }
    }
    internal sealed partial class Profile
    {
        string RhythmPath {get{return System.IO.Path.Combine(root,"rhythm.bin");}}
        string ChoicesPath {get{return Path.Combine(root,"rhythm-choices.bin");}}
        const int ChoicesMagic=0x44524301;
        // Do not join mismatched days after a rollback or interrupted pair of writes.
        void ReadChoices(SortedDictionary<DateTime,DayRow> rows){
            if(!File.Exists(ChoicesPath))return;
            using(var f=File.Open(ChoicesPath,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete))
            using(var r=new BinaryReader(f)){
                if(f.Length>6000000 || r.ReadInt32()!=ChoicesMagic)throw new InvalidDataException();
                DateTime last=DateTime.MinValue;
                while(f.Position<f.Length){
                    DateTime date=new DateTime(r.ReadInt64());
                    if(date.Date!=date || date<=last)throw new InvalidDataException();
                    last=date;
                    int done=DayRow.Count(r),skip=DayRow.Count(r),wrist=DayRow.Count(r);
                    int[] yes=null,no=null;
                    if(r.ReadBoolean()){
                        yes=new int[24];no=new int[24];int a=0,b=0;
                        for(int h=0;h<24;h++){a+=yes[h]=DayRow.Count(r);b+=no[h]=DayRow.Count(r);}
                        if(a!=done || b!=skip)throw new InvalidDataException();
                    }
                    if(wrist>done)throw new InvalidDataException();
                    DayRow row;
                    if(rows.TryGetValue(date,out row) && row.Done==done && row.Skip==skip){
                        row.Completed=yes;row.Skipped=no;row.Actions[5]=wrist;
                    }
                }
            }
        }
        internal void StoreChoices(SortedDictionary<DateTime,DayRow> rows){
            using(var m=new MemoryStream())using(var w=new BinaryWriter(m)){
                w.Write(ChoicesMagic);
                foreach(var pair in rows){
                    DayRow row=pair.Value;
                    if(row.Completed==null && row.Actions[5]==0)continue;
                    w.Write(pair.Key.Ticks);w.Write(row.Done);w.Write(row.Skip);w.Write(row.Actions[5]);
                    w.Write(row.Completed!=null);
                    if(row.Completed!=null)for(int h=0;h<24;h++){w.Write(row.Completed[h]);w.Write(row.Skipped[h]);}
                }
                w.Flush();Commit(ChoicesPath,m.ToArray());
            }
        }
        internal SortedDictionary<DateTime,DayRow> History(){
            var rows=new SortedDictionary<DateTime,DayRow>();
            if(!File.Exists(RhythmPath))return rows;
            using(var f=File.Open(RhythmPath,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete))
            using(var r=new BinaryReader(f)){
                if(f.Length>4000000 || r.ReadInt32()!=0x44520101)throw new InvalidDataException();
                while(f.Position<f.Length)rows.Add(new DateTime(r.ReadInt64()).Date,DayRow.Read(r));
            }
            ReadChoices(rows);
            return rows;
        }
        internal void Store(SortedDictionary<DateTime,DayRow> days){
            using(var m=new MemoryStream())using(var w=new BinaryWriter(m)){
                w.Write(0x44520101);
                foreach(var pair in days){w.Write(pair.Key.Ticks);pair.Value.Write(w);}
                w.Flush();Commit(RhythmPath,m.ToArray());
            }
        }
        internal void EraseHistory(){File.Delete(ChoicesPath);File.Delete(RhythmPath);}
    }
    internal sealed class Rhythm
    {
        readonly Profile store;
        SortedDictionary<DateTime,DayRow> days;
        internal DayRow Today;
        internal int Run;
        DateTime day,last,saved,sessionDate;
        int sessionDelays;
        internal int Delays(DateTime now){
            if(!Enabled)return sessionDate==now.Date?sessionDelays:0;
            Select(now);return Today.Later;
        }
        double fraction;
        bool dirty,choicesDirty;
        internal bool Enabled,Failed;
        internal Rhythm(Profile profile){store=profile;}
        internal void Enable(bool on){
            if(on==Enabled)return;
            Flush();
            sessionDelays=0;Enabled=on;last=day=DateTime.MinValue;Run=0;fraction=0;Today=null;dirty=choicesDirty=false;days=null;
            if(!on)return;
            try{days=store==null?new SortedDictionary<DateTime,DayRow>():store.History();Failed=false;}
            catch{Failed=true;Enabled=false;}
        }
        internal void Flush(){
            if(!dirty || store==null || days==null)return;
            try{store.Store(days);if(choicesDirty){store.StoreChoices(days);choicesDirty=false;}saved=last;dirty=false;Failed=false;}catch{Failed=true;}
        }
        internal void Clear(){
            sessionDelays=0;Enable(false);
            try{if(store!=null)store.EraseHistory();Failed=false;}catch{Failed=true;}
        }
        void Select(DateTime now){
            if(day==now.Date)return;
            Flush();day=now.Date;last=now;Run=0;fraction=0;
            if(!days.TryGetValue(day,out Today))Today=new DayRow();
        }
        void Touch(){days[day]=Today;dirty=true;}
        internal void Tick(DateTime now,bool count,bool reset){
            if(!Enabled)return;
            Select(now);
            double delta=(now-last).TotalSeconds;last=now;
            if(reset || delta<0 || delta>45){
                Run=0;fraction=0;
                if(Today.Streak!=0){Today.Streak=0;Touch();}
                Flush();return;
            }
            if(!count)return;
            fraction+=delta;int add=(int)fraction;fraction-=add;
            if(add<=0 || Today.Seconds+add>86400)return;
            int current=Math.Min(add,(int)(now.TimeOfDay.TotalSeconds%3600));
            int prev=(now.Hour+23)%24;
            int a=Math.Min(3600-Today.Hours[now.Hour],current);
            int b=Math.Min(3600-Today.Hours[prev],add-current);
            Today.Hours[now.Hour]+=a;Today.Hours[prev]+=b;add=a+b;
            int before=Run/1500;Run+=add;Today.Seconds+=add;
            Today.Blocks+=Run/1500-before;Today.Best=Math.Max(Today.Best,Run);Touch();
            if((now-saved).TotalSeconds>=60)Flush();
        }
        internal void Respond(DateTime now,string message,int choice){
            if(message.Contains("临时提醒"))return;
            if(!Enabled){
                if(choice>0){
                    if(sessionDate!=now.Date){sessionDate=now.Date;sessionDelays=0;}
                    sessionDelays++;
                }
                return;
            }
            Select(now);Touch();
            bool rest=message.Contains("走走") || message.Contains("远处") || message.Contains("伸展") || message.Contains("下午茶") || message.Contains("放松手腕");
            if(choice==0 || choice==-1){Today.RecordChoice(now.Hour,choice==0);choicesDirty=true;}
            if(choice>0)Today.Later++;
            else if(choice==-2)Today.Miss++;
            else if(choice==-1){Today.Skip++;if(rest)Today.Streak++;}
            else{
                Today.Done++;
                for(int i=0;i<Reminders.Actions.Length;i++)if(message.Contains(Reminders.Actions[i]))Today.Actions[i]++;
                if(rest){Today.Breaks++;Today.Streak=0;Run=0;fraction=0;}
            }
            Flush();
        }
        internal string Phrase(string message,bool snoozed){
            if(message.Contains("临时提醒"))return message;
            if(snoozed){var now=DateTime.Now;return ReminderVoice.Return(message,now,Delays(now));}
            int round=Run/1500;
            if(Enabled && Today!=null && message!="喝水"){
                if(Today.Streak>=2)return (Today.Streak%2==0?"忙完手上这步，":"方便的时候，")+message+"就好。";
                if(Today.Streak==1)return "上次没空，这会儿要不要"+message+"？";
                if(round>=2)return "连续计时约 "+Run/60+" 分钟，"+message+"吧。";
                if(Today.Breaks>0 && Today.Breaks%2==1)return "又过了一阵，一起"+message+"吧。";
            }
            if(message=="喝水"){
                if(Enabled && Today!=null && Today.Skip>0)return Today.Skip%2==1?"水杯在手边吗？喝两口吧。":"歇一小会儿，记得喝水。";
                return "喝口水，润润嗓子吧。";
            }
            if(message=="看看远处")return "看看窗外，让眼睛歇一会儿。";
            if(message=="起来走走")return "起来走走，换个姿势吧。";
            if(message=="放松手腕")return "先放下鼠标，让手腕歇一歇吧。";
            if(message=="下午茶")return "下午茶时间，给自己留几分钟。";
            return message+"，放松一下吧。";
        }
    }

    internal sealed partial class Companion
    {
        Rhythm rhythm;
        internal string Summary{get{return rhythm==null || !rhythm.Enabled?"":"连续计时约 "+rhythm.Run/60+" 分钟 · "+rhythm.Run/1500+" 个完整时段";}}
        [StructLayout(LayoutKind.Sequential)]struct LastInput{internal uint size,tick;}
        [DllImport("user32.dll")]static extern bool GetLastInputInfo(ref LastInput input);
        static bool Away(){
            var a=new LastInput{size=8};
            return GetLastInputInfo(ref a) && unchecked((uint)Environment.TickCount-a.tick)>=300000;
        }
        internal void ConfigureRhythm(bool clear){
            if(rhythm==null)rhythm=new Rhythm(Storage);
            if(clear)rhythm.Clear();
            rhythm.Enable(Routine.Track);
            if(rhythm.Failed)Note("统计文件读写失败，请检查本地目录");
        }
    }

    internal sealed class Digest
    {
        internal readonly DateTime Start,End;
        internal readonly int Mode;
        internal readonly string Label,Range;
        internal readonly Dictionary<DateTime,DayRow> Values=new Dictionary<DateTime,DayRow>();
        internal readonly int[] Actions=new int[Reminders.Actions.Length];
        internal bool HourlyChoices=true;
        internal static string Rate(int done,int skip){
            if(done+skip==0)return "—";
            if(done==0)return "0%";
            if(skip==0)return "100%";
            int n=(int)Math.Round(100.0*done/(done+skip));
            return n==0?"<1%":n==100?">99%":n+"%";
        }
        internal string Completion{get{return Rate(Done,Skip);}}
        internal int Days,Seconds,Done,Skip,Later,Miss,Best,Blocks,Breaks;
        internal string Title{get{return Breaks>0?"给自己留了 "+Breaks+" 次小憩":Done>0?"记得照顾自己的日子":"慢慢找回自己的节奏";}}
        internal string Story{
            get{
                if(Days==0)return "这段时间还没有记录。";
                if(Skip>=3 && Skip>Done)return "有些提醒来得不巧。试试拉长提醒间隔，给手头的事留点余地。";
                if(Mode==0 && Best>=5400)return "最长连续计时达到一个半小时。下次告一段落时，可以先走两步。";
                if(Done==0)return "暂时没有点过完成。下次从一口水、一次远眺开始吧。";
                if(Mode==2 && Days>=30)return "有记录的 "+Days+" 天里，完成了 "+Blocks+" 个 25 分钟时段。明年也给自己留一点空隙。";
                if(Mode==1 && Days>=7)return "有记录的日子里，平均每天完成 "+(Done/(double)Days).ToString("0.0",CultureInfo.InvariantCulture)+" 次提醒。小小的停顿也值得留下。";
                int best=0;for(int i=1;i<Actions.Length;i++)if(Actions[i]>Actions[best])best=i;
                return "最常完成的是"+Reminders.Actions[best]+"，一共 "+Actions[best]+" 次。再忙，也给自己留一点空隙。";
            }
        }
        internal static DateTime First(DateTime date,int mode){
            return mode==0?date.Date.AddDays(-((int)date.DayOfWeek+6)%7):new DateTime(date.Year,mode==1?date.Month:1,1);
        }
        internal static DateTime Shift(DateTime d,int mode,int n){return mode==0?d.AddDays(7*n):mode==1?d.AddMonths(n):d.AddYears(n);}
        internal Digest(SortedDictionary<DateTime,DayRow> rows,DateTime date,int mode){
            Mode=mode;Start=First(date,mode);End=Shift(Start,mode,1);
            Label=new[]{"周报","月报","年报"}[mode];
            Range=mode==0?Start.ToString("yyyy.MM.dd")+" – "+End.AddDays(-1).ToString("yyyy.MM.dd"):Start.ToString(mode==1?"yyyy 年 M 月":"yyyy 年");
            foreach(var p in rows){
                if(p.Key<Start || p.Key>=End)continue;
                var d=p.Value;
                Days++;Seconds+=d.Seconds;Done+=d.Done;Skip+=d.Skip;Miss+=d.Miss;Later+=d.Later;
                Best=Math.Max(Best,d.Best);Blocks+=d.Blocks;Breaks+=d.Breaks;
                HourlyChoices&=d.HasHourly;
                for(int i=0;i<Actions.Length;i++)Actions[i]+=d.Actions[i];
                Values[p.Key]=d;
            }
        }
    }

    // Use one immutable aggregate for the settings preview and the full-size PNG.
}
