using System;
using System.Threading.Tasks;
using System.Windows.Controls;
using DotDesk.Pilot;
internal static class DayTest
{
    internal static void Run()
    {
        var h=new Habits{Begin=495,Lunch=720,Back=810,End=1040,Dinner=1030,Resume=1110,Finish=-1,Days=127};
        for(int i=0;i<1440;i++)foreach(bool half in new[]{true,false})
            Program.Check(Habits.ParseTime(Habits.Format(i,half),half)==i,"clock roundtrip");
        var day=new DateTime(2026,1,5);
        Func<int,string> at=i=>h.Period(day.AddMinutes(i));
        Program.Check(at(494)=="睡眠" && at(495)=="工作" && at(719)=="工作" && at(720)=="午休" && at(810)=="工作" && at(1040)=="睡眠","regular shift");
        h.Override=Habits.DateKey(day);h.DayMode="加班";
        Program.Check(at(1030)=="晚餐" && at(1040)=="晚餐" && at(1110)=="加班" && at(1440)=="加班","overtime");
        h.Finish=40;Program.Check(at(1479)=="加班" && at(1480)=="睡眠","overnight");
        h.DayMode="休息";Program.Check(at(900)=="休息","rest day");
        h.Finish=550;Program.Check(!h.DayValid(),"reject overlap");
        var bounds=new System.Drawing.Rectangle(-1600,0,1600,860);
        Program.Check(Companion.Destination(new System.Drawing.Point(-1580,800),true,100,new System.Drawing.Size(100,90),bounds)==new System.Drawing.Point(-1600,770),"walk bounds");
        var a=new Album();Program.Check(a.Visit(day)&&!a.Visit(day)&&a.Visit(day.AddDays(1)) && a.Days==2,"daily visits");
        Program.Check(h.Dress(new DateTime(2024,2,10))==3 && h.Dress(new DateTime(2024,6,10))==4 && h.Dress(new DateTime(2024,9,17))==5 && h.Dress(new DateTime(2024,12,25))==6,"calendar");
        h.Costume=1;Program.Check(h.Dress(new DateTime(2024,12,25))==1,"costume off");
        var r=new Reminders();var one=new Habits {Water=1,Walk=1,LookAway=0,Stretch=0,Tea=-1};
        r.Advance(one,day,false,false);r.Advance(one,day.AddSeconds(30),false,false);
        Program.Check(r.Advance(one,day.AddSeconds(60),false,false)=="喝水、起来走走","merge reminders");
        r.Later(day.AddSeconds(60),5,"喝水");one.Water=one.Walk=0;
        for(int i=90;i<360;i+=30)Program.Check(r.Advance(one,day.AddSeconds(i),false,false)==null,"not yet");
        Program.Check(r.Advance(one,day.AddSeconds(360),false,false)=="喝水","snooze");
        one.Tea=7; r.Advance(one,day.AddSeconds(390),true,false);
        Program.Check(r.Advance(one,day.AddSeconds(420),true,false)==null,"quiet tea");
        var wrist=new Reminders();
        var hand=new Habits {Water=0,Walk=0,LookAway=0,Stretch=0,Wrist=1,Tea=-1};
        wrist.Advance(hand,day,false,false);wrist.Advance(hand,day.AddSeconds(30),false,false);
        Program.Check(wrist.Advance(hand,day.AddMinutes(1),false,false)=="放松手腕","wrist independent interval");
        wrist.Later(day.AddMinutes(1),1,"放松手腕");
        wrist.Advance(hand,day.AddSeconds(90),false,false);
        Program.Check(wrist.Advance(hand,day.AddMinutes(2),false,false)=="放松手腕" && wrist.Snoozed,"wrist snooze");
        var legacy=Habits.Parse(System.Text.Encoding.UTF8.GetBytes("{\"Name\":\"\\u5c0f\\u76ae\",\"Begin\":540,\"Follow\":false,\"Override\":\"\",\"DayMode\":\"\"}"));
        Program.Check(legacy.Name=="小皮" && !legacy.Follow && !legacy.Track && legacy.Wrist==0,"legacy preference migration");
        legacy.Name="伴\\侣\"";
        Program.Check(Habits.Parse(legacy.Bytes()).Name==legacy.Name,"quoted nickname");
        var path=System.IO.Path.Combine("test-"+Guid.NewGuid().ToString("N"),"report");
        var store=new Profile(path);
        var rhythm=new Rhythm(store);
        var firsts=new System.Collections.Generic.HashSet<string>();
        for(int date=0;date<366;date++){
            var when=new DateTime(2028,1,1).AddDays(date);
            Program.Check(firsts.Add(ReminderVoice.First(when,"喝水")),"first greeting includes leap day");
        }
        foreach(int milestone in new[]{1,2,3,4,5,6,10}){
            var unique=new System.Collections.Generic.HashSet<string>();
            for(int index=0;index<403;index++){
                string line=ReminderVoice.AfterDelay(new DateTime(2027,12,1).AddDays(index),milestone);
                Program.Check(unique.Add(line) && line.Length<58 && (milestone<5 || line.Contains(milestone+" 次啦")),"annual rotation");
            }
        }
        Program.Check(ReminderVoice.Occasion(new DateTime(2024,9,17)).Contains("中秋") &&
            ReminderVoice.Occasion(new DateTime(2024,2,10)).Contains("过年") &&
            ReminderVoice.Occasion(new DateTime(2024,6,10)).Contains("端午") &&
            ReminderVoice.Occasion(new DateTime(2024,12,31)).Contains("辛苦") &&
            ReminderVoice.Occasion(day)=="","festive greetings");
        foreach(int n in new[]{5,10,30,5,10})rhythm.Respond(day,"喝水、起来走走",n);
        rhythm.Respond(day,"临时提醒",10);rhythm.Respond(day,"喝水",-2);rhythm.Respond(day,"喝水",0);
        Program.Check(rhythm.Delays(day)==5 && rhythm.Delays(day.AddDays(1))==0 && new Rhythm(store).Delays(day)==0,"session without tracking");
        rhythm.Clear();Program.Check(rhythm.Delays(day)==0,"clear session");
        rhythm.Tick(day,true,false);rhythm.Respond(day,"起来走走",-1);
        Program.Check(!new Habits().Track && !System.IO.Directory.Exists(path),"no tracking by default");
        rhythm.Enable(true);
        var start=day.AddHours(9).AddMinutes(59).AddSeconds(40);
        for(int j=0;j<=100;j++)rhythm.Tick(start.AddSeconds(30*j),true,false);
        DateTime end=start.AddSeconds(3000);
        Program.Check(rhythm.Today.Hours[9]==20 && rhythm.Today.Hours[10]==2980 && rhythm.Today.Blocks==2 && rhythm.Run==3000,"hour split and work blocks");
        var initial=rhythm.Phrase("起来走走",false);
        rhythm.Respond(end,"起来走走",-1);
        var again=rhythm.Phrase("起来走走",false);
        rhythm.Respond(end,"起来走走",5);rhythm.Respond(end,"起来走走",-2);
        Program.Check(initial!=again && rhythm.Today.Streak==1 && rhythm.Today.Skip==1 && rhythm.Today.Miss==1 && rhythm.Today.Later==1,"skip, timeout, delay");
        rhythm.Respond(end,"起来走走",-1);
        Program.Check(again!=rhythm.Phrase("起来走走",false),"gentler after two");
        rhythm.Respond(end,"喝水",0);Program.Check(rhythm.Run==3000,"water does not reset work");
        rhythm.Respond(end,"起来走走、伸展身体",0);
        Program.Check(rhythm.Run==0 && rhythm.Today.Breaks==1 && rhythm.Today.Done==2 && rhythm.Today.Streak==0,"merged rest counts once");
        rhythm.Respond(end,"临时提醒到时间啦",0);
        Program.Check(rhythm.Today.Done==2 && rhythm.Today.Completed[10]==2 && rhythm.Today.Skipped[10]==2,"merged once, no timeout, snooze or temporary");
        Program.Check(Poster.ChoiceLevel(0,0)==0 && Poster.ChoiceLevel(0,1)==1 && Poster.ChoiceLevel(1,3)==2 &&
            Poster.ChoiceLevel(2,2)==3 && Poster.ChoiceLevel(3,1)==4 && Poster.ChoiceLevel(4,0)==5,"distinct no-data and completion boundaries");
        Program.Check(Digest.Rate(0,0)=="—" && Digest.Rate(1,2)=="33%" && Digest.Rate(0,3)=="0%" && Digest.Rate(3,0)=="100%","rate rounding");
        rhythm.Tick(end.AddSeconds(20),true,false);rhythm.Tick(end.AddSeconds(40),false,true);
        Program.Check(rhythm.Run==0,"pause");
        rhythm.Tick(end.AddDays(1),true,false);Program.Check(rhythm.Today.Skip==0,"next day reset");
        rhythm.Enable(false);rhythm.Respond(end,"起来走走",-1);
        var resumed=new Rhythm(store);resumed.Enable(true);
        Program.Check(resumed.Delays(day)==1 && resumed.Delays(day.AddDays(1))==0,"saved delays");
        Console.WriteLine("PASS - 366 daily greetings, 7 snooze milestones x 403 days, holidays, tracking off and restart.");
        var rows=store.History();
        foreach(int mode in new[]{0,1,2}){
            var d=new Digest(rows,day,mode);
            Program.Check(d.Skip==2 && d.Done==2 && d.Days==1 && d.Seconds==3020 && d.Blocks==2 && d.Actions[3]==1,"history totals");
            Program.Check(d.Completion=="50%" && d.HourlyChoices && Poster.Shade(rows[day],10,true)==3 &&
                Poster.Shade(rows[day],9,true)==0 && Poster.Shade(rows[day],9,false)==1,"stored choices and work independent");
            var sample=OptionsDialog.Sample(mode);
            Poster.Save(new Poster().Render(sample,true,false,false),new[]{"work-week.png","work-month.png","work-year.png"}[mode]);
            foreach(bool health in new[]{false,true}){
                var compact=new Poster().Render(sample,true,true,health);
                Program.Check(compact.PixelHeight==1440 && compact.PixelWidth==1080,"compact render in both modes");
            }
            var image=new Poster().Render(sample,true);
            Poster.Save(image,new[]{"week.png","month.png","year.png"}[mode]);
            Program.Check(image.PixelWidth==1080 && image.PixelHeight==1440 && sample.Days>0,"export dimensions");
        }
        Poster.Save(new Poster().Render(OptionsDialog.Sample(0),true,true),"safe.png");
        Program.Check(Digest.First(new DateTime(2027,1,1),0)==new DateTime(2026,12,28) && Digest.Shift(new DateTime(2028,2,1),1,1)==new DateTime(2028,3,1),"year boundary and leap");
        rhythm.Enable(true);
        rhythm.Respond(end.AddHours(1),"看看远处、放松手腕、起来走走、喝水、伸展身体、下午茶",0);
        rhythm.Enable(false);
        var all=store.History()[day];
        Program.Check(all.Completed[11]==1 && all.Done==3 && all.Breaks==2 && all.Actions[5]==1 &&
            all.Actions[0]==2 && all.Actions[2]==1 && all.Actions[4]==1,"six actions and merged denominator");
        var hourlyFile=System.IO.Path.Combine(path,"rhythm-choices.bin");
        Program.Check(new System.IO.FileInfo(System.IO.Path.Combine(path,"rhythm.bin")).Length==164,"legacy layout");
        System.IO.File.Delete(hourlyFile);
        rows=store.History();
        var oldWeek=new Digest(rows,day,0);
        Program.Check(!oldWeek.HourlyChoices && oldWeek.Completion=="60%" && rows[day].Hours[10]==3000,"older day retains daily rate and work hours");
        new Poster().Render(oldWeek);
        rhythm.Enable(true);rhythm.Respond(end,"放松手腕",0);rhythm.Enable(false);
        all=store.History()[day];
        Program.Check(!all.HasHourly && all.Actions[5]==1 && all.Done==4,"mixed day stays daily");
        rhythm.Clear();Program.Check(store.History().Count==0 && !System.IO.File.Exists(hourlyFile),"erase both");
        Console.WriteLine("PASS - dual maps, choices, six activities, legacy and mixed weeks, exports and clean-up.");
        Console.WriteLine("PASS - opt-in, hourly sums, streaks, snooze vs skip vs ignored, merged actions, persistence, daily rollover, reports, PNG and erase.");
        Console.WriteLine("PASS - 2880 clock roundtrips, boundaries, overtime, overnight, breaks and manual day override.");
    }
}
