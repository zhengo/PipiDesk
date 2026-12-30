using System;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Text;
using Forms=System.Windows.Forms;

namespace DotDesk.Pilot
{
    internal sealed partial class Habits
    {
        public int Costume=0;
        public bool Growth=true, WalkAround=false;
        internal static readonly string[] Outfits={"节日自动","常服","元旦皇冠","春节围巾","端午粽叶","中秋兔耳","圣诞帽","星星发卡"};
        internal int Dress(DateTime d)
        {
            return Costume!=0?Costume:Festival(d);
        }
        internal static int Festival(DateTime d)
        {
            if(d.Month==1 && d.Day==1)return 2;
            if(d.Month==12 && d.Day==25)return 6;
            var cal=new ChineseLunisolarCalendar();
            if(d<cal.MinSupportedDateTime || d>cal.MaxSupportedDateTime)return 1;
            int leap=cal.GetLeapMonth(cal.GetYear(d)),m=cal.GetMonth(d),n=cal.GetDayOfMonth(d);
            if(leap==m)return 1;
            if(leap>0 && m>leap)m--;
            return m==1 && n<=3?3:m==5 && n==5?4:m==8 && n==15?5:1;
        }
    }
    internal sealed class Album
    {
        public int Days,Friends,Done;
        public string Last="";
        internal bool Visit(DateTime d)
        {
            string k=Habits.DateKey(d);
            if(String.CompareOrdinal(k,Last)<=0)return false;
            Last=k;Days++;return true;
        }
        internal int Level{get{return Days+Friends+Done;}}
        internal string Title{get{return Level<5?"初识":Level<25?"好伙伴":"老搭档";}}
    }
    internal sealed partial class Profile
    {
        internal Album LoadAlbum()
        {
            try{
                string f=Path.Combine(root,"album.json");
                if(File.Exists(f) && new FileInfo(f).Length<2048){
                    var a=FlatSettings.Decode<Album>(File.ReadAllText(f));
                    if(a!=null && a.Days>=0 && a.Done>=0 && a.Friends>=0 && a.Level>=0)return a;
                }
            }catch{}
            return new Album();
        }
        internal void SaveAlbum(Album a){Commit(Path.Combine(root,"album.json"),FlatSettings.Encode(a));}
    }
    internal sealed partial class OptionsDialog
    {
        ComboBox clothes;
        CheckBox growth,wander;
        void PlayControls(Habits h)
        {
            var list=Ui<StackPanel>("PlayList");list.Children.Clear();
            var a=pet.Book;
            list.Children.Add(new TextBlock{Text=h.Name+"  ·  "+a.Title,FontSize=20,FontWeight=FontWeights.Bold});
            Info(list,"陪伴 "+a.Days+" 天   /   互动 "+a.Friends+" 次   /   完成提醒 "+a.Done+" 次");
            Row(list,"在本机记录成长",growth=new CheckBox{IsChecked=h.Growth});
            Row(list,"空闲时在附近散步",wander=new CheckBox{IsChecked=h.WalkAround});
            Info(list,"散步时小脚会伸出来，走动范围约一个身位。鼠标靠近时停下，移到身上会睁眼看你。");
            var names=(string[])Habits.Outfits.Clone();
            if(a.Level<5)Array.Resize(ref names,7);
            Row(list,"装扮",clothes=Pick(names,h.Costume>=names.Length?0:h.Costume,"装扮"));
            Info(list,"节日自动会在元旦、正月初一至初三、端午、中秋和圣诞当天换上配饰。选择常服可关闭。");
            Info(list,a.Level<5?"再积累 "+(5-a.Level)+" 点解锁星星发卡。陪伴一天、互动一次或完成提醒各加一点。":"已解锁星星发卡。随时可以在装扮中换上。");
            Info(list,"右键可以喂饼干、玩球。用鼠标轻轻来回摸头也有回应。完成提醒仅在报告记录也开启时累计。关闭成长会暂停累计。");
        }
        void SavePlay(Habits h){h.WalkAround=wander.IsChecked==true;h.Growth=growth.IsChecked==true;h.Costume=clothes.SelectedIndex;}
    }
    internal sealed partial class Companion
    {
        internal Album Book;
        DateTime earned;
        internal void DressUp(int id){Motion.Dress(id);}
        internal void Earn(bool reminder)
        {
            if(!Routine.Growth || !reminder && (DateTime.UtcNow-earned).TotalSeconds<3)return;
            if(reminder)Book.Done++;else{Book.Friends++;earned=DateTime.UtcNow;}
            SaveBook();
        }
        void SaveBook(){try{if(Storage!=null)Storage.SaveAlbum(Book);}catch{Note("本次成长记录未能保存");}}
        int lastDress=-1, lastVisit=-1;
        void Visit()
        {
            var now=DateTime.Now;int day=now.Year*400+now.DayOfYear;
            if(lastVisit!=day || lastDress!=Routine.Costume){
                DressUp(Routine.Dress(now));lastDress=Routine.Costume;lastVisit=day;
            }
            if(Routine.Growth && IsVisible && !locked && Book.Visit(now))SaveBook();
        }
        void Play(string symbol)
        {
            Display();if(Motion.Sleeping)Motion.Rest(false);
            Motion.Reaction(symbol);Earn(false);
        }
        void InstallPlay()
        {

            var play=new Forms.ToolStripMenuItem("陪它玩"){Name="\uEB51"};
            play.DropDownItems.Add("摸摸头",null,delegate{Play("♥");});
            play.DropDownItems.Add("喂饼干",null,delegate{Play("🍪");});
            play.DropDownItems.Add("玩球",null,delegate{Play("⚽");});
            play.DropDownItems.Add("走两步",null,delegate{Dispatcher.BeginInvoke(new Action(WalkNow));});
            menu.Items.Add(play);
        }
    }
}
