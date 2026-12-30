using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Interop;
using Screen=System.Windows.Forms.Screen;

namespace DotDesk.Pilot
{
    internal sealed class Preferences
    {
        internal bool Enter, Taskbar;
        internal bool Popup=true, Hints=true, OnTop=true;
        internal byte[] Pack()
        {
            return new byte[]{1,(byte)((Enter?1:0)|(Taskbar?2:0)|(Popup?4:0)|(Hints?8:0)|(OnTop?16:0))};
        }
        internal static Preferences Parse(byte[] bytes)
        {
            if(bytes.Length!=2 || bytes[0]!=1 || bytes[1]>=32) return new Preferences();
            int flags=bytes[1];
            return new Preferences { Enter=(flags&1)!=0, Taskbar=(flags&2)!=0,
                Popup=(flags&4)!=0, Hints=(flags&8)!=0, OnTop=(flags&16)!=0 };
        }
    }

    // Create a visible, per-user Startup shortcut only on an explicit opt-in.
    // Tests pass a temporary directory. Never edit shortcuts owned by other apps.
    internal sealed class StartupLink
    {
        const string marker="DotDesk / Desktop companion - start at sign-in";
        readonly string directory;
        readonly string executable=Assembly.GetExecutingAssembly().Location;
        internal StartupLink(string directory) { this.directory=directory; }
        internal string FileName
        {
            get {
                if(String.IsNullOrWhiteSpace(directory)) throw new IOException();
                return Path.Combine(directory,"DotDesk.lnk");
            }
        }
        bool Inspect(string path,bool create)
        {
            object shell=null, shortcut=null;
            try {
                shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
                shortcut=((dynamic)shell).CreateShortcut(Path.GetFullPath(path));
                dynamic item=shortcut;
                if(create) {
                    item.TargetPath=executable;
                    item.WorkingDirectory=Path.GetDirectoryName(executable);
                    item.Description=marker;
                    item.Arguments="";
                    item.Save();
                    return true;
                }
                if((string)item.Description!=marker || !String.IsNullOrEmpty((string)item.Arguments))
                    throw new IOException("Shortcut conflict");
                return String.Equals((string)item.TargetPath,executable,StringComparison.OrdinalIgnoreCase);
            }
            finally {
                if(shortcut!=null) Marshal.FinalReleaseComObject(shortcut);
                if(shell!=null) Marshal.FinalReleaseComObject(shell);
            }
        }
        internal bool Enabled { get { return File.Exists(FileName) && Inspect(FileName,false); } }
        internal void Set(bool value)
        {
            var path=FileName;
            bool exists=File.Exists(path);
            if(exists && Inspect(path,false) && value) return;
            if(!value) { if(exists) File.Delete(path); return; }
            Directory.CreateDirectory(directory);
            string pending=Path.Combine(directory,"DotDesk-"+Guid.NewGuid().ToString("N")+".lnk");
            try {
                Inspect(pending,true);
                if(!Inspect(pending,false)) throw new IOException();
                if(exists) File.Replace(pending,path,null);
                else File.Move(pending,path);
            }
            finally { if(File.Exists(pending)) File.Delete(pending); }
        }
    }

    internal sealed partial class OptionsDialog
    {
        readonly Companion pet;
        readonly StartupLink startup;
        readonly bool hadStartup;
        readonly bool oldVersion;
        string pendingRemoval;
        internal readonly Window View;
        internal T Ui<T>(string name) where T:class {return (T)View.FindName(name);}
        bool Read(string name) {return Ui<CheckBox>(name).IsChecked==true;}
        void Set(string name,bool value){Ui<CheckBox>(name).IsChecked=value;}
        void Load(Preferences data,int width)
        {
            Set("EnterSend",data.Enter);
            Set("Pin",data.Taskbar);
            Set("Popup",data.Popup);
            Set("Hints",data.Hints);
            Set("OnTop",data.OnTop);
            Ui<RadioButton>("Size"+width).IsChecked=true;
        }
        void ReadHabits(Habits h)
        {
            Ui<TextBlock>("OptionsTitle").Text=h.Name+"设置";PlayControls(h);ReportControls(h);ReminderControls(h);DayControls(h);Ui<TextBox>("Nick").Text=h.Name;Set("Follow",h.Follow);
            Ui<ComboBox>("Motion").SelectedIndex=h.Motion;
        }
        void Hint()
        {
            Ui<TextBlock>("Shortcut").Text=Read("EnterSend")?"Shift + Enter 换行，Ctrl + Enter 也可发送":"Enter 换行，Ctrl + Enter 发送";
        }
        internal void RefreshPetTop(){Set("PetTop",pet.PetTop);}
        internal void RefreshConnection()
        {
            bool saved=pet.Storage!=null && pet.Storage.Saved;
            if(pet.ActivePanel!=null && pet.Chat.Cloud){
                Ui<TextBlock>("ConnectionInfo").Text=saved?"已保留授权，切回原伙伴后可管理":"切回原伙伴后可连接";
                Ui<Button>("RemoveAccess").Visibility=Visibility.Collapsed;
                CancelRemoval();return;
            }
            string action=pet.ActivePanel!=null?pet.Chat.RemovalAction:saved?"忘记授权":null;
            if(pendingRemoval!=null && pendingRemoval!=action) CancelRemoval();
            Ui<TextBlock>("ConnectionInfo").Text=pet.ActivePanel==null?(saved?"已保存授权，尚未连接":"未连接，可在聊天窗连接"):pet.Chat.ConnectionInfo+(pet.Chat.Active?" · "+pet.Chat.Account:"");
            var button=Ui<Button>("RemoveAccess");
            button.Content=action==null?"":action+"…";
            button.Visibility=action==null?Visibility.Collapsed:Visibility.Visible;
        }
        void CancelRemoval()
        {
            if(pendingRemoval==null)return;
            pendingRemoval=null;
            Ui<FrameworkElement>("ConfirmPanel").Visibility=Visibility.Collapsed;
            Ui<FrameworkElement>("SettingsBody").IsEnabled=true;
        }
        void AskRemoval()
        {
            string action=pet.Chat.RemovalAction;
            if(action==null || pendingRemoval!=null) return;
            pendingRemoval=action;
            bool connected=pet.Chat.Active;
            Ui<TextBlock>("ConfirmTitle").Text=connected?"断开 Slack 连接？":"忘记 Slack 授权？";
            Ui<Button>("ConfirmRemoval").Content=connected?"确认断开":"确认忘记";
            Ui<FrameworkElement>("SettingsBody").IsEnabled=false;
            Ui<FrameworkElement>("ConfirmPanel").Visibility=Visibility.Visible;
            Ui<Button>("CancelRemoval").Focus();
        }
        internal OptionsDialog(Companion owner,StartupLink link)
        {
            pet=owner; startup=link;
            using(var data=typeof(OptionsDialog).Assembly.GetManifestResourceStream("Options.xaml"))
                View=(Window)XamlReader.Load(data);
            Ui<ContentControl>("Portrait").Content=new Character();
            Ui<FrameworkElement>("Bar").MouseLeftButtonDown+=delegate(object s,MouseButtonEventArgs e){
                if(e.LeftButton==MouseButtonState.Pressed)View.DragMove();
            };
            Ui<CheckBox>("EnterSend").Checked+=delegate {Hint();};
            Ui<CheckBox>("EnterSend").Unchecked+=delegate {Hint();};
            var keys=Ui<ComboBox>("KeyBind");
            for(int i=0;i<=78;i++) keys.Items.Add(Shortcut.Label(i));
            keys.SelectedIndex=pet.DesiredKey;
            if(pet.CurrentKey!=pet.DesiredKey)Fail("原快捷键不可用，请重新选择。");
            InitPartners();InitAbout();RefreshPetTop();Load(owner.Prefs,(int)owner.Width);ReadHabits(owner.Routine);
            Hint();
            RefreshConnection();
            Ui<Button>("RemoveAccess").Click+=delegate { AskRemoval(); };
            Ui<Button>("CancelRemoval").Click+=delegate { CancelRemoval(); };
            Ui<Button>("ConfirmRemoval").Click+=delegate {
                string action=pendingRemoval;
                if(action==null) return;
                CancelRemoval();
                bool ok=pet.Chat.DisconnectFromSettings(action);
                RefreshConnection();
                var info=Ui<TextBlock>("ConnectionInfo");
                info.Text=ok?"本机授权已清除，可在聊天窗重新连接":"未能清除本机授权，请稍后重试";
            };
            View.Deactivated+=delegate { if(pendingRemoval!=null) CancelRemoval(); };
            try {
                hadStartup=link.Enabled;
                oldVersion=!hadStartup && File.Exists(link.FileName);
                Set("Launch",hadStartup || oldVersion);
                if(oldVersion) Ui<TextBlock>("LaunchInfo").Text="已有其他版本启动项，保存时更新为当前版本";
            }
            catch {
                Ui<CheckBox>("Launch").IsEnabled=false;
                Ui<TextBlock>("LaunchInfo").Text="无法读取启动项，已保留原有配置";
            }
            Ui<Button>("Save").Click+=delegate {Save();};
            Ui<Button>("Dismiss").Click+=delegate {View.Close();};
            Ui<Button>("Reset").Click+=delegate {
                Set("PetTop",true);Load(new Preferences(),100);
                keys.SelectedIndex=24;ReadHabits(new Habits());
                if(Ui<CheckBox>("Launch").IsEnabled) Set("Launch",false);
            };
            View.PreviewKeyDown+=delegate(object s,KeyEventArgs e) {
                if(e.Key==Key.Escape) {
                    e.Handled=true;
                    if(pendingRemoval!=null) CancelRemoval(); else View.Close();
                }
            };
            View.Loaded+=delegate {
                var area=Screen.FromHandle(owner.Anchor).WorkingArea;
                var h=new WindowInteropHelper(View).Handle;
                View.MaxHeight=Math.Max(250,(area.Height-20)*96.0/Desktop.GetDpiForWindow(h));
                View.UpdateLayout();
                var box=Desktop.Rect(h);
                Desktop.Move(h,new System.Drawing.Point(area.Left+Math.Max(0,(area.Width-box.Width)/2),
                    area.Top+Math.Max(0,(area.Height-box.Height)/2)));
                View.Opacity=1;
            };
        }
        void Fail(string text){Ui<TextBlock>("Failure").Text=text;Ui<TextBlock>("Failure").Visibility=Visibility.Visible;}
        void Save()
        {
            var data=new Preferences {Enter=Read("EnterSend"), Taskbar=Read("Pin"),Popup=Read("Popup"),
                Hints=Read("Hints"),OnTop=Read("OnTop")};
            bool change=Ui<CheckBox>("Launch").IsEnabled && (oldVersion || Read("Launch")!=hadStartup);
            var habits=pet.Routine.Clone();
            habits.Name=Ui<TextBox>("Nick").Text.Trim();
            habits.Motion=Ui<ComboBox>("Motion").SelectedIndex;
            habits.Follow=Read("Follow");
            habits.Track=!Erasing && tracking.IsChecked==true;SavePlay(habits);if(!StoreDay(habits)||!StoreReminders(habits))return;
            if(!habits.Valid()){Fail("请设置 1 到 12 个字符的昵称。");return;}
            int key=Ui<ComboBox>("KeyBind").SelectedIndex,old=pet.CurrentKey;
            if(!pet.Register(key)){Fail("快捷键被占用，请选择其他组合或关闭。");return;}
            try {
                if(pet.Storage!=null) {pet.Storage.WriteRoutine(habits);pet.Storage.WriteKey(key);pet.Storage.WritePrefs(data);}
                if(change) startup.Set(Read("Launch"));
                if(pet.Storage!=null && pet.PetTop!=Read("PetTop"))pet.Storage.SavePetTop(Read("PetTop"));
            }
            catch {
                pet.Register(old);
                try {if(pet.Storage!=null) {pet.Storage.WriteRoutine(pet.Routine);pet.Storage.WriteKey(pet.DesiredKey);pet.Storage.WritePrefs(pet.Prefs);}} catch {}
                Ui<TextBlock>("Failure").Text="无法保存，请检查目录权限或系统启动项限制。";
                Ui<TextBlock>("Failure").Visibility=Visibility.Visible;
                return;
            }
            int size=Ui<RadioButton>("Size76").IsChecked==true?76:Ui<RadioButton>("Size150").IsChecked==true?150:100;
            pet.PetTop=Read("PetTop");pet.ClearRequested=Erasing;pet.Routine=habits;pet.DesiredKey=key;pet.Apply(data,size);
            View.Close();
        }
    }
}
