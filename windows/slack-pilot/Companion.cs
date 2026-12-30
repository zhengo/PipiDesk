using System;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Point = System.Drawing.Point;
using Forms = System.Windows.Forms;

[assembly: AssemblyTitle("PipiDesk")]
[assembly: AssemblyVersion("0.15.1.0")]
[assembly: AssemblyInformationalVersion("0.15.1")]
[assembly: TargetFramework(".NETFramework,Version=v4.8")]
[assembly: InternalsVisibleTo("Pilot.Tests")]

namespace DotDesk.Pilot
{
    internal sealed partial class Companion : Surface
    {
        readonly Gesture drag=new Gesture();

        internal readonly Tip hint=new Tip();
        readonly DispatcherTimer blink=new DispatcherTimer();
        PetMenu backing;
        internal PetMenu menu {get{if(backing==null){backing=new PetMenu();BuildMenu();}return backing;}}
        readonly System.Drawing.Icon icon;
        readonly Forms.NotifyIcon tray;
        internal Panel ActivePanel;
        Speech speech;
        readonly Func<Panel> createPanel;
        internal Panel Chat {get{return ActivePanel??(ActivePanel=createPanel());}}
        internal Speech Bubble {get{InitWindows();return speech??(speech=new Speech(this));}}
        internal bool ChatOpen {get{return Link!=null?Link.Chat:ActivePanel!=null && ActivePanel.Expanded;}}
        internal bool Speaking {get{return Link!=null?Link.Speaking:speech!=null && speech.IsVisible;}}
        internal void PlaceSpeech(){if(Speaking)speech.Position();}
        void Reposition(){if(Link!=null){Link.Command("move");return;}if(ActivePanel!=null)ActivePanel.Position();else PlaceSpeech();}
        internal Shortcut Hotkey;
        internal Habits Routine;
        internal readonly Movement Motion;
        internal int DesiredKey;
        internal bool PetTop=true;
        internal int Width,Height;
        internal bool Marked,Ended;
        bool hover,ended,loaded;
        internal event EventHandler Loaded,Closed;
        internal void Badge(bool on){Marked=on;if(Worker==null)Motion.Draw();}
        internal void Note(string label){if(Worker!=null){Worker.Send("note "+label);return;}if(IsVisible && !HasSettings)hint.Tell(Handle,label,3400);}
        internal void ReadLast(){if(Worker==null)Display();if(Link!=null){if(!Marked && !Link.Speaking && Link.Child==null && !Link.HasMemory){Note("本次还没有收到私信");return;}Link.Command("recent",true);return;}if(speech!=null && Bubble.Recent.Length!=0) Bubble.OpenLast(true);else Note("本次还没有收到私信");}
        internal Preferences Prefs { get; private set; }
        internal OptionsDialog Settings { get; private set; }
        internal bool UsingMenu { get { return Worker!=null?Worker.UsingMenu:(backing!=null && backing.Visible) || drag.Pressed; } }
        readonly StartupLink startup;
        internal readonly Profile Storage;
        Forms.ToolStripMenuItem sizes;

        internal Companion(Func<Slack> factory,Func<Login,CancellationToken,Task<string>> login,Profile storage=null,StartupLink link=null,WindowWorker worker=null) : base(false,worker==null && (storage==null || storage.PetTop()))
        {
            Title="PipiDesk · 桌面小皮";
            Storage=storage;Anchor=Handle;Worker=worker;
            Routine=storage==null?new Habits():storage.ReadRoutine();
            Prefs=storage==null?new Preferences():storage.ReadPrefs();
            startup=link??new StartupLink(Environment.GetFolderPath(Environment.SpecialFolder.Startup));
            PetTop=storage==null || storage.PetTop();Topmost=PetTop;
            int width=100;
            Point? position=storage==null?null:storage.ReadDisplay(out width);
            Width=width; Height=(int)Math.Round(width*0.92);
            if(Worker==null)Motion=new Movement(this);
            Hotkey=new Shortcut(Handle);
            DesiredKey=storage==null?24:storage.ReadKey();
            createPanel=()=>{InitWindows();return new Panel(this,factory,login);};
            if(Worker!=null){Book=storage==null?new Album():storage.LoadAlbum();return;}
            Book=storage==null?new Album():storage.LoadAlbum();
            ConfigureRhythm(false);
            Microsoft.Win32.SystemEvents.SessionSwitch+=SessionChanged;
            endNotice.Tick+=delegate{if(Notice==null || !Notice.IsMouseOver){if(Notice!=null && Notice.IsVisible)rhythm.Respond(DateTime.Now,currentReminder,-2);HideReminder();}};
            icon=System.Drawing.Icon.ExtractAssociatedIcon(typeof(Companion).Assembly.Location);
            tray=new Forms.NotifyIcon {Icon=icon,Text=Title,Visible=true};
            tray.MouseClick+=delegate(object sender,Forms.MouseEventArgs e) {
                if(e.Button==Forms.MouseButtons.Right){ShowMenu(Forms.Cursor.Position);}
                if(e.Button==Forms.MouseButtons.Left) { Display(); ShowChat(); }
            };
            Loaded+=delegate {
                Desktop.Place(Handle,position,null);
                Wave();
                ApplyChat();RefreshTitle();CheckDay();
                if(!Hotkey.Set(DesiredKey)) Note("快捷键已占用，请在设置中更换");
                else if(Prefs.Hints && !ChatOpen) hint.Tell(Handle,"单击聊天 · 右键设置",2400);
            };
            stepper.Tick+=Step;blink.Interval=TimeSpan.FromSeconds(4);
            blink.Tick+=delegate { EnsurePetOrder();CheckDay();ReminderTick();WalkTick();Motion.Tick(); };
            blink.Start();
        }

        internal void ShowMenu(Point point){
            Motion.Leave();
            if(IsVisible)SetForegroundWindow(Handle);
            menu.Show(point);
        }
        void BuildMenu(){
            int width=Width;
            sizes=new Forms.ToolStripMenuItem("桌面显示");
            menu.Items.Add(new Forms.ToolStripMenuItem("个人状态"){Name="identity",Enabled=false});
            menu.Items.Add(new Forms.ToolStripSeparator());
            var compose=menu.Items.Add("打开聊天",null,delegate { Display(); ToggleChat(); });
            compose.Name="\uE8F2";
            menu.Items.Add("智能体中心",null,delegate{OpenPartners();}).Name="\uE716";
            menu.Items.Add("最近回复",null,delegate { ReadLast(); }).Name="\uE823";
            menu.Items.Add(new Forms.ToolStripSeparator());
            var shift=new Forms.ToolStripMenuItem("今日作息");
            shift.DropDownItems.Add("今天加班",null,delegate{Today("加班");});
            shift.DropDownItems.Add("现在收工",null,delegate{Today("休息");});
            shift.DropDownItems.Add("恢复周计划",null,delegate{Today("");});
            shift.Name="\uE787";menu.Items.Add(shift);InstallReminders();InstallPlay();
            menu.Items.Add(new Forms.ToolStripSeparator());
            sizes.Name="\uE7F4";
            foreach(int size in new[]{76,100,150})
            {
                var item=new Forms.ToolStripMenuItem(size==76?"迷你":size==100?"小号（默认）":"原始大小");
                item.Tag=size;
                item.Checked=size==width;
                item.Click+=delegate { ResizePet(size); };
                sizes.DropDownItems.Add(item);
            }
            menu.Items.Add(sizes);
            sizes.DropDownItems.Add(new Forms.ToolStripSeparator());
            var always=new Forms.ToolStripMenuItem("玩偶置顶"){Name="petTop",Checked=PetTop};
            sizes.DropDownItems.Add(always);
            always.Click+=delegate{
                try{
                    if(Storage!=null)Storage.SavePetTop(!PetTop);
                    PetTop=!PetTop;Topmost=PetTop;always.Checked=PetTop;
                    if(Link!=null)Link.Command("pet-top");
                    Note(PetTop?"玩偶已置顶":"玩偶已取消置顶");
                }catch{Note("未能保存玩偶置顶设置");}
            };
            var visibility=sizes.DropDownItems.Add("隐藏玩偶",null,delegate {
                if (!IsVisible) { Display(); return; }
                if(Link!=null)Link.Command("hide");else{if(ActivePanel!=null)Chat.Fold();if(Speaking)Bubble.Dismiss(false);}HideReminder();hint.Dismiss(); Hide();
            });
            sizes.DropDownItems.Add("移回主屏",null,delegate {
                Display(); Desktop.Place(Handle,null,null); Reposition(); Remember();
            });
            menu.Items.Add("我的节奏",null,delegate{OpenReport();}).Name="\uE9D2";
            menu.Items.Add("设置",null,delegate{OpenSettings();}).Name="\uE713";
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("退出",null,delegate { Close(); }).Name="exit";
            menu.Opened+=delegate{if(Link!=null)Link.Command("sync");};
            menu.Closed+=delegate{if(Link!=null)Link.Command("sync");};
            menu.Opening+=delegate { always.Checked=PetTop;shift.Enabled=!HasSettings && Routine.Schedule;shift.Text="今日作息";compose.Text=ChatOpen?"收起聊天":"打开聊天"; visibility.Text=IsVisible?"隐藏玩偶":"显示玩偶"; hint.Dismiss();
                menu.UpdateTheme(Desktop.GetDpiForWindow(Handle),Routine.Name,Period,Shortcut.Label(Hotkey.Value),icon); };
            if(Offline)menu.Enabled=false;
        }
        [System.Runtime.InteropServices.DllImport("user32.dll")]static extern bool SetForegroundWindow(IntPtr h);
        bool Offline;
        void RefreshTitle()
        {
            Title=Routine.Name+" · PipiDesk";
            tray.Text=Title;
        }
        static bool initialized;
        static void InitWindows(){
            if(initialized)return;
            System.Windows.Media.RenderOptions.ProcessRenderMode=RenderMode.SoftwareOnly;
            initialized=true;
        }
        internal void ToggleChat(){if(Link!=null)Link.Command("toggle",true);else Chat.Toggle();}
        internal void ShowChat(){if(Link!=null)Link.Command("show",true);else Chat.Show(true);}
        void ApplyChat(){
            if(Link!=null){if(Prefs.Taskbar)Link.Command("taskbar",true);return;}
            if(ActivePanel!=null || Prefs.Taskbar)Chat.ApplyOptions();
        }
        internal bool ClearRequested;
        internal void OpenReport(){
            if(Link!=null){rhythm.Flush();hint.Dismiss();Link.Command("report",true);return;}
            OpenSettings();Settings.GoToReport();
        }
        internal void OpenSettings(){
            if(Link!=null){rhythm.Flush();hint.Dismiss();Link.Command("settings",true);return;}
            LocalSettings();
        }
        void LocalSettings()
        {
            hint.Dismiss();
            if(Settings==null)
            {
                HideReminder();InitWindows();Settings=new OptionsDialog(this,startup);
                Settings.View.Closed+=delegate {
                    Settings=null;
                    if(!ended && ChatOpen) Chat.Show(true);
                };
                Settings.View.Show();
            }
            Settings.View.Activate();
        }
        internal void Apply(Preferences prefs,int size)
        {
            Prefs=prefs;
            if(Worker!=null){
                Width=size;Worker.CurrentKey=DesiredKey;Worker.Send((ClearRequested?"wipe ":"save ")+size);ClearRequested=false;
                ApplyChat();if(ActivePanel!=null)Chat.Names();return;
            }
            ConfigureRhythm(ClearRequested);ClearRequested=false;
            if(Storage!=null)PetTop=Storage.PetTop();Topmost=PetTop;
            hint.Dismiss();
            if((int)Width!=size) ResizePet(size);
            ApplyChat();
            Motion.Leave();if(ActivePanel!=null)Chat.Names();RefreshTitle();CheckDay();
        }
        void Remember()
        {
            ResetWalk();
            if(Storage!=null) Storage.WriteDisplay((int)Width,Desktop.Rect(Handle).Location);
        }
        internal void ResizePet(int size)
        {
            if(size!=76 && size!=100 && size!=150) return;
            Display();
            var before=Desktop.Rect(Handle);
            Width=size; Height=(int)Math.Round(size*0.92);
            Motion.Draw();
            if(sizes!=null)foreach(Forms.ToolStripItem item in sizes.DropDownItems) if(item.Tag is int)((Forms.ToolStripMenuItem)item).Checked=(int)item.Tag==size;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(delegate {
                if(ended) return;
                var after=Desktop.Rect(Handle);
                var pos=new Point(before.Left+(before.Width-after.Width)/2,before.Bottom-after.Height);
                Desktop.Place(Handle,pos,null);
                Remember(); Reposition();
            }));
        }
        internal void Wave() {if(Worker!=null)Worker.Send("wave");else Motion.Wave();}
        internal void Display()
        {
            if (ended) return;
            if(Worker!=null){Worker.Send("display");return;}
            if (!IsVisible) Show();
            hint.Dismiss();
            Desktop.Place(Handle,Desktop.Rect(Handle).Location,null);
            Wave();
        }
        void EnsurePetOrder(){
            if(!ended && Worker==null && IsVisible && !UsingMenu && PetTop && !Topmost)Topmost=true;
        }
        internal void Show(){
            if(ended)return;
            Motion.Draw();Reveal();Topmost=PetTop;
            if(!loaded){loaded=true;if(Loaded!=null)Loaded(this,EventArgs.Empty);}
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(EnsurePetOrder));
        }
        protected override void WndProc(ref Forms.Message m){
            if(loaded && !ended && (m.Msg==0x1C && m.WParam==IntPtr.Zero || m.Msg==0x1f) && backing!=null && backing.Visible)
                backing.Close(Forms.ToolStripDropDownCloseReason.AppFocusChange);
            if(m.Msg==16 && loaded){Close();return;}
            if(loaded && !ended){
                if(m.Msg==0x20){Forms.Cursor.Current=drag.Moved?Forms.Cursors.SizeAll:Forms.Cursors.Hand;m.Result=new IntPtr(1);return;}
                bool handled=false;
                m.Result=Message(Handle,m.Msg,m.WParam,m.LParam,ref handled);
                if(handled)return;
            }
            base.WndProc(ref m);
        }
        internal void Close()
        {
            if(ended)return;
            ended=Ended=true;
            if(rhythm!=null)rhythm.Flush();if(Link!=null)Link.Dispose();
            if(Worker!=null){CloseWindows();hint.Dispose();Dispose();return;}
            ResetWalk();blink.Stop(); Microsoft.Win32.SystemEvents.SessionSwitch-=SessionChanged;HideReminder();if(Notice!=null)Notice.Dispose(); if(Hotkey!=null)Hotkey.Dispose(); if(Link==null)CloseWindows();
            hint.Dispose();Motion.Dispose();
            tray.Visible=false; tray.Dispose(); icon.Dispose(); if(backing!=null)backing.Dispose();
            Dispose();if(Closed!=null)Closed(this,EventArgs.Empty);
        }
        void CloseWindows(){if(speech!=null)speech.Shutdown(); if(Settings!=null) Settings.View.Close(); if(ActivePanel!=null)Chat.Dispose();}
        IntPtr Message(IntPtr handle,int msg,IntPtr w,IntPtr l,ref bool handled)
        {
            if (ended) return IntPtr.Zero;
            switch(msg)
            {
                case 0x312:
                    if(Hotkey.Id!=0 && w.ToInt32()==Hotkey.Id) {
                        handled=true;
                        Dispatcher.BeginInvoke(new Action(delegate {
                            if(ended)return;
                            if(HasSettings){OpenSettings();return;}
                            Display(); ToggleChat();
                        }));
                    }
                    return IntPtr.Zero;
                case 0x21: handled=true;return new IntPtr(3);
                case 0x007e: case 0x001a: case 0x02e0: ResetWalk();
                    Dispatcher.BeginInvoke(new Action(delegate {
                        if (!ended && IsVisible && !drag.Pressed) {
                            Motion.Draw();Desktop.Place(Handle,Desktop.Rect(Handle).Location,null);
                            Reposition();
                        }
                    }));
                    return IntPtr.Zero;
                case 0x215: if(drag.Moved)Motion.Land();drag.Cancel(); Forms.Cursor.Current=Forms.Cursors.Hand;return IntPtr.Zero;
                case 0x2a3: hover=false;Motion.Leave();hint.Dismiss();return IntPtr.Zero;
                case 0x200: case 0x201: case 0x202: case 0x203: case 0x205: break;
                default: return IntPtr.Zero;
            }
            if (!IsVisible) return IntPtr.Zero;
            var point=new Point((short)(long)l,(short)((long)l>>16));
            Desktop.ClientToScreen(handle,ref point);
            if(msg==0x205)
            {
                if (!drag.Pressed){ShowMenu(point);}
                handled=true;
            }
            else if(msg==0x201 || msg==0x203)
            {
                hint.Dismiss();
                HideReminder();Motion.Reset();drag.Start(point,Desktop.Rect(handle).Location,Desktop.GetDpiForWindow(handle));
                Desktop.SetCapture(handle);handled=true;
            }
            else if(drag.Pressed)
            {
                var next=drag.Move(point);
                if(next.HasValue)
                {
                    Forms.Cursor.Current=Forms.Cursors.SizeAll;Motion.Pull(next.Value.X-Desktop.Rect(handle).Left);
                    Desktop.Place(handle,next.Value,point);
                    Reposition();
                }
                if(msg==0x202)
                {
                    bool moved=drag.Moved;
                    drag.Cancel();Desktop.ReleaseCapture();Forms.Cursor.Current=Forms.Cursors.Hand;
                    if(moved) {Motion.Land();Remember();}
                    if(!moved)Dispatcher.BeginInvoke(new Action(delegate {
                        if (!ended) {
                            hint.Dismiss();
                            if(Marked && !Speaking && !ChatOpen)ReadLast();
                            else ToggleChat();
                        }
                    }));
                }
                handled=true;
            }
            else if(msg==0x200 && (backing==null || !backing.Visible))
            {
                var r=Desktop.Rect(handle);
                Motion.Move(2.0*(point.X-r.Left)/Math.Max(1,r.Width)-1,2.0*(point.Y-r.Top)/Math.Max(1,r.Height)-1);
                if(hover)return IntPtr.Zero;
                hover=true; Desktop.WatchLeave(handle); Wave();
                if (Prefs.Hints && !ChatOpen && !Speaking && !HasSettings) hint.Tell(handle,"单击聊天 · 右键设置",0);
            }
            return IntPtr.Zero;
        }

        internal static Companion Create(bool preview,WindowWorker worker){
            return new Companion(()=>new Slack(),(login,ct)=>login.Authorize(delegate(string address) {
                var p=Process.Start(new ProcessStartInfo(address){UseShellExecute=true,Verb="open",ErrorDialog=false});
                if(p!=null)p.Dispose();
            },ct),preview?null:Profile.Local(),null,worker);
        }

        [STAThread] static void Main(string[] args)
        {
            if(args.Length>0 && args[0]=="--windows"){WindowWorker.Run(args);return;}
            bool first;
            using(var wake=new EventWaitHandle(false,EventResetMode.AutoReset,args.Length==1 && args[0]=="--offline-preview"?@"Local\DotDesk.OfflinePreview":@"Local\DotDesk.SlackPilot",out first))
            {
                if(!first){wake.Set();return;}

                var dispatcher=Dispatcher.CurrentDispatcher;
                bool preview=args.Length==1 && args[0]=="--offline-preview";
                var pet=Create(preview,null);
                pet.Link=new WindowLink(pet,preview);
                pet.Offline=preview;
                if(preview){
                    pet.Routine=Habits.Parse(new Habits{Track=true}.Bytes());
                    pet.ConfigureRhythm(false);
                }
                pet.Closed+=delegate{dispatcher.BeginInvokeShutdown(DispatcherPriority.Normal);};
                if(args.Length==1 && args[0]=="--compose")
                    pet.Loaded+=delegate {pet.ShowChat();};
                var signal=ThreadPool.RegisterWaitForSingleObject(wake,delegate {
                    if(!dispatcher.HasShutdownStarted)dispatcher.BeginInvoke(new Action(pet.Display));
                },null,Timeout.Infinite,false);
                try { pet.Show();Dispatcher.Run(); }
                finally { signal.Unregister(null); Forms.Application.ExitThread(); }
            }
        }
    }
}
