using System;
using System.IO;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Media.Imaging;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Input;
using System.Windows.Interop;
using DotDesk.Pilot;

class WindowTests {
    static System.Collections.Generic.List<T> Find<T>(DependencyObject root,Func<T,bool> keep) where T:DependencyObject{
        var result=new System.Collections.Generic.List<T>();
        foreach(var x in LogicalTreeHelper.GetChildren(root)){
            var obj=x as DependencyObject;if(obj==null)continue;
            var match=obj as T;if(match!=null && keep(match))result.Add(match);
            result.AddRange(Find<T>(obj,keep));
        }
        return result;
    }
    static int status=1;
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h,int msg,IntPtr w,IntPtr l);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h,int index);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h,uint cmd);
    static bool NoTaskbar(Window w)
    {
        IntPtr hwnd=new WindowInteropHelper(w).Handle;
        if(hwnd==IntPtr.Zero || w.ShowInTaskbar) return false;
        int style=GetWindowLong(hwnd,-20);
        return (style & 0x40000)==0 && (GetWindow(hwnd,4)!=IntPtr.Zero || (style & 0x80)!=0);
    }
    static void Press(DotDesk.Pilot.Panel p, string id)
    {
        p.Ui<Button>(id).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }
    static void Choose(OptionsDialog dialog,string id)
    {
        var b=dialog.Ui<Button>(id);
        Program.Check(b.IsEnabled && b.IsVisible,"setting available: "+id);
        b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }
    static void Tap(Companion pet)
    {
        var pos=new IntPtr((40<<16)|40);
        SendMessage(pet.Handle,0x201,new IntPtr(1),pos);
        SendMessage(pet.Handle,0x202,IntPtr.Zero,pos);
    }
    static void TogglePin(DotDesk.Pilot.Panel p)
    {
        var peer=new ToggleButtonAutomationPeer(p.Ui<ToggleButton>("KeepOpen"));
        ((IToggleProvider)peer.GetPattern(PatternInterface.Toggle)).Toggle();
    }
    static bool Enter(DotDesk.Pilot.Panel p)
    {
        var input=p.Ui<TextBox>("Draft");
        if(!input.IsKeyboardFocusWithin)Keyboard.Focus(input);
        var key=new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(input),Environment.TickCount,Key.Enter);
        key.RoutedEvent=Keyboard.PreviewKeyDownEvent;
        input.RaiseEvent(key);
        return key.Handled;
    }
    static void Capture(Window w,string file)
    {
        w.UpdateLayout();
        var r=new RenderTargetBitmap((int)Math.Ceiling(w.ActualWidth*2),(int)Math.Ceiling(w.ActualHeight*2),192,192,PixelFormats.Pbgra32);
        r.Render(w);
        var png=new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(r));
        using(var f=File.Create(file)) png.Save(f);
    }
    static int Main() {
        // Destroy the GUI apartment and its native callbacks before CLR teardown.
        var ui=new System.Threading.Thread(RunWindows);
        ui.SetApartmentState(System.Threading.ApartmentState.STA);
        ui.Start();
        ui.Join();
        return status;
    }
    static void RunWindows() {
        RenderOptions.ProcessRenderMode=RenderMode.SoftwareOnly;
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        app.DispatcherUnhandledException+=delegate(object s,DispatcherUnhandledExceptionEventArgs e) {
            Console.Error.WriteLine(e.Exception);e.Handled=true;app.Shutdown(1);
        };
        DayTest.Run();
        var mock=new MockSlack();
        int starts=0;
        var folder="test-"+Guid.NewGuid().ToString("N");
        var storage=new Profile(folder);
        storage.WriteKey(47);storage.WriteRoutine(new Habits{Track=true});
        var startup=new StartupLink(Path.Combine(Path.GetFullPath(folder),"mock-startup"));
        var pet=new Companion(()=>new Slack(mock),(login,ct)=>{starts++;return Task.FromResult("local");},storage,startup);
        pet.Show();
        Program.Check(pet.ActivePanel==null,"start without loading chat");
        var chat=pet.Chat;
        app.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(async delegate {
            try {
                Program.Check(pet.Width==100 && pet.Height==92,"compact default");
                pet.Snapshot("small.png",true);
                SendMessage(pet.Handle,0x205,IntPtr.Zero,new IntPtr((38<<16)|38));
                await Task.Delay(60);
                var surface=pet.menu;
                using(var testIcon=System.Drawing.Icon.ExtractAssociatedIcon(typeof(Companion).Assembly.Location)){
                surface.UpdateTheme(DotDesk.Desktop.GetDpiForWindow(pet.Handle),"小皮","工作",Shortcut.Label(24),testIcon);
                Program.Check(surface.Visible && surface.Items.Count>9,"right click opens menu");
                using(var shot=new System.Drawing.Bitmap(surface.Width,surface.Height)){
                    surface.DrawToBitmap(shot,surface.ClientRectangle);shot.Save("menu.png");
                }
                var panelItem=(System.Windows.Forms.ToolStripMenuItem)surface.Items["\uE7F4"];
                panelItem.ShowDropDown();await Task.Delay(160);
                var list=panelItem.DropDown;
                Program.Check(list.Visible && list.Items.Count==7,"display submenu");
                using(var shot=new System.Drawing.Bitmap(list.Width,list.Height)){
                    list.DrawToBitmap(shot,list.ClientRectangle);shot.Save("submenu.png");
                }
                var subCenter=list.PointToScreen(new System.Drawing.Point(list.Width/2,list.Height/2));
                surface.DismissOutside(subCenter,false);
                Program.Check(surface.Visible && list.Visible,"submenu hit stays open");
                surface.DismissOutside(new System.Drawing.Point(-30000,-30000),false);
                Program.Check(!surface.Visible && !list.Visible,"outside dismisses entire menu");
                pet.ShowMenu(new System.Drawing.Point(280,210));await Task.Delay(80);
                surface.DismissOutside(surface.PointToScreen(new System.Drawing.Point(60,60)),true);
                Program.Check(!surface.Visible,"Esc dismisses menu");
                pet.ShowMenu(new System.Drawing.Point(280,210));await Task.Delay(80);
                SendMessage(pet.Handle,0x1C,IntPtr.Zero,IntPtr.Zero);
                Program.Check(!surface.Visible,"other app dismisses");
                var top=(System.Windows.Forms.ToolStripMenuItem)list.Items["petTop"];
                Program.Check(top.Checked && storage.PetTop() && pet.PetTop,"pet default pinned");
                top.PerformClick();
                Program.Check(!pet.PetTop && !storage.PetTop() && (GetWindowLong(pet.Handle,-20)&8)==0 && pet.Prefs.OnTop,"turn pet pin off only");
                top.PerformClick();
                Program.Check(pet.PetTop && storage.PetTop() && (GetWindowLong(pet.Handle,-20)&8)!=0,"topmost window restored");
                Console.WriteLine("PASS - outside dismissal, submenu, Esc and app deactivation.");}await Task.Delay(120);

                pet.Motion.Rest(false);
                SendMessage(pet.Handle,0x200,IntPtr.Zero,new IntPtr((50<<16)|85));
                Program.Check(!pet.Motion.Enabled || pet.Motion.Watching,"real hover");await Task.Delay(120);pet.Motion.Move(.7,-.4);await Task.Delay(350);
                pet.Snapshot("eyes.png",true);SendMessage(pet.Handle,0x2a3,IntPtr.Zero,IntPtr.Zero);await Task.Delay(380);Program.Check(!pet.Motion.Watching,"leave closes eyes");
                for(int n=1;n<45;n++){
                    pet.Motion.Pose(n/45.0,1);pet.Snapshot("walk"+n+".png",true);
                }
                pet.Motion.Pose(.38,1);pet.Snapshot("stride.png",true);pet.Motion.Reset();pet.Snapshot("rest.png",true);
                if(pet.Motion.Enabled && !pet.Quiet()){
                    var home=DotDesk.Desktop.Rect(pet.Handle);
                    pet.WalkNow();await Task.Delay(700);
                    Program.Check(DotDesk.Desktop.Rect(pet.Handle).Left!=home.Left,"walk moved");
                    for(int retry=0;retry<70 && DotDesk.Desktop.Rect(pet.Handle).Location!=home.Location;retry++)await Task.Delay(100);
                    Program.Check(DotDesk.Desktop.Rect(pet.Handle).Location==home.Location,"walk returns");
                }
                pet.ShowReminder("喝水");
                Program.Check(pet.Notice.IsVisible && (GetWindowLong(pet.Notice.Handle,-20)&0x80)!=0,"notice");
                pet.Notice.Snapshot("water.png",false);
                int m=(int)DotDesk.Desktop.GetDpiForWindow(pet.Notice.Handle);
                var done=new IntPtr(((DotDesk.Desktop.Rect(pet.Notice.Handle).Height-27*m/96)<<16)|(30*m/96));
                SendMessage(pet.Notice.Handle,0x201,new IntPtr(1),done);
                SendMessage(pet.Notice.Handle,0x202,IntPtr.Zero,done);
                Program.Check(!pet.Notice.IsVisible,"native reminder response");
                for(int nth=1;nth<=5;nth++){
                    pet.ShowReminder("喝水");
                    var point=new IntPtr(((DotDesk.Desktop.Rect(pet.Notice.Handle).Height-27*m/96)<<16)|(149*m/96));
                    SendMessage(pet.Notice.Handle,0x201,new IntPtr(1),point);
                    SendMessage(pet.Notice.Handle,0x202,IntPtr.Zero,point);
                    Program.Check(!pet.Notice.IsVisible && pet.hint.Feedback.IsVisible,"snooze feedback");
                    if(nth==5)pet.hint.Feedback.Snapshot("snooze5.png",false);
                }
                pet.hint.Dismiss();
                for(int i=2;i<=7;i++){pet.DressUp(i);pet.Snapshot("dress"+i+".png",true);}
                pet.CheckDay();
                Program.Check(storage.LoadAlbum().Done==1,"saved progress");
                pet.ResizePet(76);
                await Task.Delay(240);
                int savedWidth;
                Program.Check(storage.ReadDisplay(out savedWidth).HasValue && savedWidth==76 && pet.Width==76,"persist size");
                pet.ResizePet(100); await Task.Delay(220);
                var pos=new IntPtr((60<<16)|60);
                SendMessage(pet.Handle,0x201,new IntPtr(1),pos);
                SendMessage(pet.Handle,0x202,IntPtr.Zero,pos);
                await Task.Delay(250);
                Program.Check(chat.View.IsVisible && starts==0,"native composer on click");
                Program.Check(NoTaskbar(chat.View) && (GetWindowLong(pet.Handle,-20)&0x80)!=0,"chat open and pet both off taskbar");
                Capture(chat.View,"input.png");
                chat.Ui<TextBox>("Draft").Text="你好 & 测试";
                Tap(pet); await Task.Delay(180);
                Program.Check(!chat.Expanded && !chat.View.IsVisible,"toggle closed");
                Tap(pet); await Task.Delay(180);
                Program.Check(chat.Expanded && chat.Ui<TextBox>("Draft").Text=="你好 & 测试","reopen with draft");
                var other=new Window { Title="PipiDesk · 测试", Width=120, Height=90, ShowInTaskbar=false, Left=45, Top=45 };
                Program.Check(!storage.ReadPin() && chat.Ui<ToggleButton>("KeepOpen").IsChecked==false,"default unpinned");
                other.Show();other.Activate();await Task.Delay(220);
                Program.Check(other.IsActive && !chat.Expanded,"losing focus dismisses unpinned chat");
                Tap(pet);await Task.Delay(190);
                Program.Check(chat.Expanded && chat.Ui<TextBox>("Draft").Text=="你好 & 测试","outside click preserves draft");
                TogglePin(chat);await Task.Delay(120);
                Program.Check(storage.ReadPin(),"pin saved");
                Capture(chat.View,"pinned.png");
                other.Activate();await Task.Delay(220);
                Program.Check(other.IsActive && chat.Expanded,"pinned survives deactivation");
                chat.Show(true);Press(chat,"Fold");await Task.Delay(160);
                Program.Check(!chat.Expanded,"X closes pinned chat");
                Tap(pet);await Task.Delay(160);
                TogglePin(chat);await Task.Delay(120);
                Program.Check(!storage.ReadPin() && chat.Expanded,"unpin does not close immediately");
                other.Activate();await Task.Delay(190);
                Program.Check(!chat.Expanded,"unpin restores outside dismissal");
                other.Close();Tap(pet);await Task.Delay(200);
                Press(chat,"Options"); await Task.Delay(260);
                var opts=pet.Settings;
                Program.Check(opts!=null && opts.View.IsVisible && !startup.Enabled,"settings with startup off");
                Program.Check(!opts.Ui<Button>("RemoveAccess").IsVisible,"nothing to remove while disconnected");
                Program.Check(chat.Expanded,"opening settings does not dismiss chat");
                Program.Check(NoTaskbar(opts.View) && NoTaskbar(chat.View),"settings and chat off taskbar");
                Capture(opts.View,"options.png");
                opts.Ui<TabControl>("Pages").SelectedIndex=1;await Task.Delay(160);Capture(opts.View,"day.png");
                opts.Ui<TabControl>("Pages").SelectedIndex=2;await Task.Delay(160);Capture(opts.View,"reminders.png");
                opts.Ui<TabControl>("Pages").SelectedIndex=3;await Task.Delay(160);Capture(opts.View,"play.png");
                string opened=null;
                int lookups=0;
                opts.AboutBrowser=url=>opened=url;
                opts.AboutClient=()=>{lookups++;return new AboutMock{Status=System.Net.HttpStatusCode.NotFound};};
                opts.Ui<TabControl>("Pages").SelectedIndex=6;await Task.Delay(180);
                Program.Check(lookups==0 && opts.Ui<TextBlock>("BuildNumber").Text=="v"+ProductInfo.Build && opts.Ui<Button>("OpenSite").IsVisible,"about is offline by default");
                Capture(opts.View,"about.png");
                Choose(opts,"OpenSite");await Task.Delay(90);
                Program.Check(opened==null && opts.Ui<TextBlock>("AboutMessage").Text==ProductInfo.NotReady,"site pending state");
                Choose(opts,"OpenRepo");await Task.Delay(90);
                Program.Check(opened==null && opts.Ui<TextBlock>("AboutMessage").Text==ProductInfo.Unpublished,"repo pending state");
                Choose(opts,"CheckUpdate");await Task.Delay(90);
                Program.Check(opened==null && !opts.Ui<Button>("ViewRelease").IsVisible && lookups==3,"no fake update");
                opts.AboutClient=()=>new AboutMock{Payload="{\"product\":\"pipidesk\",\"ready\":true}"};
                Choose(opts,"OpenSite");await Task.Delay(90);
                Program.Check(opened==ProductInfo.Website,"site browser");
                opts.AboutClient=()=>new AboutMock{Payload="{\"full_name\":\"zhengo/PipiDesk\",\"private\":false}"};
                Choose(opts,"OpenRepo");await Task.Delay(90);
                Program.Check(opened==ProductInfo.Git,"repo browser");
                opened=null;
                opts.AboutClient=()=>new AboutMock{Payload="[{\"tag_name\":\"windows/v9.0.1\",\"draft\":false,\"prerelease\":false}]"};
                Choose(opts,"CheckUpdate");await Task.Delay(90);
                Program.Check(opened==null && opts.Ui<Button>("ViewRelease").IsVisible,"update manual");
                Choose(opts,"ViewRelease");await Task.Delay(90);
                Program.Check(opened==ProductInfo.Git+"/releases","release notes");
                opened=null;opts.AboutClient=()=>new AboutMock{Delay=true,Payload="{\"product\":\"pipidesk\",\"ready\":true}"};
                Choose(opts,"OpenSite");
                opts.Ui<TabControl>("Pages").SelectedIndex=0;await Task.Delay(110);
                Program.Check(opened==null && opts.Ui<Button>("Save").IsVisible && opts.Ui<Button>("OpenSite").IsEnabled,"about cancel on navigation");
                Console.WriteLine("PASS - About version, manual website readiness, repository, update and cancellation.");
                opts.GoToReport();await Task.Delay(250);Capture(opts.View,"report.png");
                var report=opts.Ui<StackPanel>("ReportList");
                Action<string> chartClick=delegate(string text){
                    Find<Button>(report,b=>b.Content as string==text)[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    opts.View.UpdateLayout();
                };
                chartClick("查看示例");
                Program.Check(Find<TextBlock>(report,b=>b.Text=="完成率").Count==1,"default habit map");
                foreach(bool work in new[]{false,true}){
                chartClick(work?"工作强度":"健康习惯");
                foreach(int n in new[]{1,2,0}){
                    chartClick(new[]{"周报","月报","年报"}[n]);await Task.Delay(140);
                    var squares=Find<Border>(report,b=>b.Tag as string=="rhythm-cell");
                    Program.Check(squares.Count==new[]{168,30,365}[n],"calendar count");
                    foreach(var tile in squares)Program.Check(tile.ActualWidth>0 && tile.ActualWidth==tile.ActualHeight,"square in layout");
                    Program.Check(Find<TextBlock>(report,b=>b.Text==(work?"累计计时":"完成率")).Count==1,"metric switched");
                    Capture(opts.View,(work?"work-":"")+new[]{"myweek.png","mymonth.png","myyear.png"}[n]);
                    squares[0].RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0){RoutedEvent=UIElement.MouseEnterEvent});
                    Program.Check(Find<TextBlock>(report,b=>b.Tag as string=="rhythm-detail")[0].Text.Contains("月"),"calendar hover");
                }
                }
                chartClick("健康习惯");
                chartClick("返回我的记录");
                bool previewSeen=false;
                var modal=app.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(delegate{
                    foreach(Window window in app.Windows)if(window.Title=="预览分享图"){
                        previewSeen=true;Capture(window,"preview.png");window.Close();break;
                    }
                }));
                foreach(var control in report.Children){
                    var button=control as Button;
                    if(button!=null && button.Content.ToString()=="预览分享图"){button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));break;}
                }
                Program.Check(modal.Status==DispatcherOperationStatus.Completed && previewSeen,"share preview");
                var snapshot=pet.SaveWindow();
                var copy=new Companion(()=>new Slack(new MockSlack()),(login,ct)=>Task.FromResult("never"),null,startup);
                copy.RestoreWindow(snapshot);
                Program.Check(copy.Chat.Ui<TextBox>("Draft").Text=="你好 & 测试","volatile draft resume");
                copy.Close();
                opts.Ui<TabControl>("Pages").SelectedIndex=0;await Task.Delay(120);
                opts.Ui<CheckBox>("Launch").IsChecked=true;
                opts.Ui<Button>("Dismiss").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Program.Check(!startup.Enabled,"cancel does not create shortcut");
                await Task.Delay(150);
                Program.Check(chat.Expanded && chat.View.IsActive,"focus returns from settings");
                Press(chat,"Options"); await Task.Delay(160);
                opts=pet.Settings;
                foreach(string sw in new[]{"EnterSend","Pin","Launch"})opts.Ui<CheckBox>(sw).IsChecked=true;
                opts.Ui<CheckBox>("Hints").IsChecked=false;
                opts.Ui<CheckBox>("PetTop").IsChecked=false;
                opts.Ui<RadioButton>("Size76").IsChecked=true;
                chat.Ui<TextBlock>("PetName").FontSize=12; // Keep the test marker visible on the shared desktop.
                opts.Ui<TextBox>("Nick").Text="小皮（测试）";opts.Ui<ComboBox>("Motion").SelectedIndex=2;
                opts.Ui<Button>("Save").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(250);
                Program.Check(!pet.PetTop && (GetWindowLong(pet.Handle,-20)&8)==0 && !storage.PetTop() && pet.Prefs.OnTop,"settings disable only pet topmost");
                Program.Check(pet.Settings==null && startup.Enabled && pet.Prefs.Taskbar && pet.Prefs.Enter && !pet.Prefs.Hints && pet.Width==76,"apply compact, taskbar, test shortcut and keyboard settings");
                Program.Check(chat.Expanded && chat.View.ShowInTaskbar && (GetWindowLong(new WindowInteropHelper(chat.View).Handle,-20)&0x40000)!=0,"live taskbar enable");
                Program.Check(chat.Ui<TextBlock>("PetName").Text=="小皮（测试）" && storage.ReadRoutine().Motion==2,"persisted name and activity");
                pet.Motion.Pull(40);pet.Motion.Land();pet.Motion.Reaction("♥");
                Tap(pet);await Task.Delay(220);
                Program.Check(!chat.Expanded && chat.View.IsVisible && chat.View.ShowInTaskbar && chat.View.WindowState==WindowState.Minimized,"taskbar retained");
                Tap(pet);await Task.Delay(240);
                Program.Check(chat.Expanded && chat.Ui<TextBox>("Draft").Text=="你好 & 测试","restore minimized chat with draft");
                Program.Check(!DotDesk.Pilot.Panel.SendKey(false,ModifierKeys.None) &&
                    DotDesk.Pilot.Panel.SendKey(true,ModifierKeys.None) &&
                    !DotDesk.Pilot.Panel.SendKey(true,ModifierKeys.Shift) &&
                    DotDesk.Pilot.Panel.SendKey(false,ModifierKeys.Control) &&
                    DotDesk.Pilot.Panel.SendKey(true,ModifierKeys.Control),"key modes");
                Enter(chat);
                Program.Check(starts==0 && mock.sent==0,"Enter before connection is inert");
                Press(chat,"Send");
                Program.Check(starts==0 && mock.sent==0 && chat.Ui<FrameworkElement>("Setup").IsVisible,"explicit auth only");
                await Task.Delay(100);Capture(chat.View,"setup.png");
                chat.Ui<TextBox>("Client").Text="12345.67890";
                chat.Ui<TextBox>("Peer").Text="U22222222";
                Press(chat,"Authorize");
                await Task.Delay(300);
                Program.Check(starts==1 && mock.sent==0 && chat.Active && mock.read==0,"no auto send");
                Program.Check(!chat.Ui<Button>("Switch").IsVisible,"no disconnect in composer");
                Press(chat,"Switch");
                Program.Check(chat.Active && storage.Saved,"stale header click cannot disconnect");
                Program.Check(chat.Ui<TextBox>("Draft").Text=="你好 & 测试","draft preserved");
                Capture(chat.View,"connected.png");
                TogglePin(chat);await Task.Delay(150);
                Capture(chat.View,"connected-pin.png");
                var hwnd=new WindowInteropHelper(chat.View).Handle;
                chat.View.Activate();chat.Ui<TextBox>("Draft").Focus();await Task.Delay(150);
                Program.Check(chat.Ui<TextBox>("Draft").IsKeyboardFocusWithin,"IME focus");
                SendMessage(hwnd,0x10D,IntPtr.Zero,IntPtr.Zero);
                Enter(chat);
                Program.Check(mock.sent==0,"composition does not post");
                SendMessage(hwnd,0x10E,IntPtr.Zero,IntPtr.Zero);
                bool hoverRead=false;
                pet.Bubble.MouseEnter+=delegate{hoverRead=true;};
                Program.Check(Enter(chat),"Enter handled");
                await Task.Delay(350);
                Program.Check(mock.sent==1 && mock.read==2 && pet.Bubble.IsVisible && pet.Bubble.ShowInTaskbar==false,"one post then bubble");
                string contents=pet.Bubble.Recent;
                Program.Check(contents.Contains("reply") && contents.Contains("new") && !contents.Contains("self") && !contents.Contains("other"),"bubble contents");
                Capture(pet.Bubble,"bubble.png");
                Program.Check(chat.Expanded,"pinned chat remains open");
                Program.Check(pet.Bubble.Unread || hoverRead,"unread until bubble receives hover");
                pet.Bubble.Dismiss(false);pet.ReadLast();
                Program.Check(!pet.Bubble.Unread && pet.Bubble.Body==contents,"reopen recent reply");
                pet.Bubble.Dismiss(true);
                Press(chat,"Refresh");
                await Task.Delay(150);
                Program.Check(mock.sent==1 && mock.read==4 && contents==pet.Bubble.Recent,"refresh no duplicates");
                Press(chat,"Pause");await Task.Delay(300);
                Press(chat,"Fold");
                Program.Check(!chat.Expanded,"fold");
                Program.Check(pet.Hotkey.Id!=0,"shortcut registered");
                SendMessage(pet.Handle,0x312,new IntPtr(pet.Hotkey.Id),IntPtr.Zero);
                for(int i=0;i<25 && !chat.Ui<TextBox>("Draft").IsKeyboardFocused;i++)await Task.Delay(40);
                Program.Check(chat.Expanded && chat.Ui<TextBox>("Draft").IsKeyboardFocused,"WM_HOTKEY focuses draft");
                TogglePin(chat);pet.Prefs.Popup=false;
                chat.Ui<TextBox>("Draft").Text="你好 & 测试";Press(chat,"Send");await Task.Delay(320);
                Program.Check(mock.sent==2 && !chat.Expanded && !pet.Bubble.IsVisible && pet.Bubble.Unread,"quiet delivery unpinned: "+mock.sent+" "+chat.Expanded+" "+pet.Bubble.IsVisible+" "+pet.Bubble.Unread+" "+chat.Ui<TextBlock>("Status").Text);
                pet.ReadLast();await Task.Delay(90);
                Program.Check(!chat.Expanded && pet.Bubble.IsVisible,"reply without composer");
                pet.Bubble.Dismiss(true);TogglePin(chat);
                Program.Check(storage.Saved,"saved on connect");
                pet.Close();
                pet=new Companion(()=>new Slack(new MockSlack()),(login,ct)=>{starts++;return Task.FromResult("unexpected");},storage,startup);
                pet.Show();
                await Task.Delay(200);
                chat=pet.Chat;
                chat.Ui<TextBlock>("PetName").FontSize=12;
                Program.Check(!chat.Expanded && chat.View.WindowState==WindowState.Minimized && pet.Prefs.Enter && pet.Width==76 && startup.Enabled,"persist and start minimized");
                chat.View.WindowState=WindowState.Normal; await Task.Delay(300);
                Program.Check(chat.Expanded,"taskbar restore");
                Program.Check(!pet.PetTop && (GetWindowLong(pet.Handle,-20)&8)==0 && pet.Prefs.OnTop,"pet topmost off survives restart");
                Program.Check(chat.Ui<ToggleButton>("KeepOpen").IsChecked==true,"pin persists across restart");
                TogglePin(chat);
                Press(chat,"Options");await Task.Delay(150);
                var reset=pet.Settings;
                Program.Check(NoTaskbar(reset.View),"no duplicate button for settings");
                reset.Ui<Button>("Reset").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Program.Check(reset.Ui<ComboBox>("KeyBind").SelectedIndex==24,"default key");
                reset.Ui<ComboBox>("KeyBind").SelectedIndex=47;
                reset.Ui<Button>("Save").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(200);
                Program.Check(pet.PetTop && (GetWindowLong(pet.Handle,-20)&8)!=0 && storage.PetTop(),"defaults restore pet topmost");
                Program.Check(!startup.Enabled && !pet.Prefs.Taskbar && !pet.Prefs.Enter && pet.Width==100 && !storage.ReadPrefs().Enter,"restore defaults removes test shortcut");
                Program.Check(chat.Expanded && NoTaskbar(chat.View),"live taskbar disable while chatting");
                chat.Fold(); await Task.Delay(120);
                Program.Check(!chat.View.IsVisible,"unpinned fold");
                chat.Show(true); await Task.Delay(300);
                Program.Check(chat.Expanded && NoTaskbar(chat.View),"reopened chat stays off taskbar");
                Program.Check(starts==1 && chat.Active && chat.Ui<TextBox>("Draft").Text=="" && pet.Bubble.Recent=="","resume without browser or chat text");
                chat.Ui<TextBox>("Draft").Text="原伙伴草稿";
                chat.Api=()=>new PartnerApi(new CloudMock());
                Press(chat,"Route");await Task.Delay(180);
                var partners=pet.Settings;
                var group=partners.Ui<StackPanel>("AgentList");
                Program.Check(group.IsVisible,"center via partner chip");
                Program.Check(Find<Border>(group,b=>b.Tag as string=="workbuddy-status").Count==1 && Find<Button>(group,b=>(b.Content as string??"").Contains("WorkBuddy")).Count==0,"WorkBuddy status only");
                Capture(partners.View,"workbuddy.png");
                Func<string,int,Button> byLabel=(label,index)=>Find<Button>(group,b=>b.Content as string==label)[index];
                Action<Button> click=button=>button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                click(byLabel("＋ 阿里百炼",0));await Task.Delay(100);
                var edits=Find<TextBox>(group,b=>true);
                edits[0].Text="设计助手";edits[1].Text=CloudMock.Ali().Target;
                Find<PasswordBox>(group,b=>true)[0].Password=CloudMock.Ali().Access;
                click(byLabel("保存连接",0));await Task.Delay(100);
                Program.Check(chat.Partners.Items.Count==1 && !chat.Cloud && storage.Saved,"adding assistant never changes current partner");
                click(byLabel("＋ 扣子",0));await Task.Delay(120);
                edits=Find<TextBox>(group,b=>true);
                edits[0].Text="日程管家";edits[1].Text=CloudMock.Bot().Target;edits[2].Text=CloudMock.Bot().Client;
                click(byLabel("去扣子授权",0));await Task.Delay(300);
                Program.Check(chat.Partners.Items.Count==2 && storage.LoadPartners().Items.Count==2,"PKCE test add");
                Capture(partners.View,"agents.png");
                click(byLabel("使用",0));await Task.Delay(140);
                Program.Check(chat.Route=="阿里百炼" && chat.Ui<TextBox>("Draft").Text=="" && !chat.Ui<CheckBox>("Mention").IsVisible,"cloud route isolated");
                Choose(partners,"Dismiss");await Task.Delay(100);
                chat.Ui<TextBox>("Draft").Text="模拟问题";Press(chat,"Send");await Task.Delay(160);
                Program.Check(chat.Ui<Border>("ConsentBox").IsVisible && chat.Ui<TextBlock>("FeeText").Text.Contains("单独计费") && chat.Current.Count==0,"paid route has warning");
                Capture(chat.View,"cost.png");Press(chat,"CancelCost");
                Program.Check(chat.Current.Count==0 && chat.Ui<TextBox>("Draft").Text=="模拟问题" && !chat.Ui<Border>("ConsentBox").IsVisible,"cancel preserves draft");
                Press(chat,"Send");Press(chat,"AcceptCost");await Task.Delay(250);
                Program.Check(pet.Bubble.Recent.Contains("百炼模拟回复") && storage.LoadPartners().Current.Session=="local-session","bailian bubble");
                pet.Bubble.Dismiss(true);chat.Show(true);
                chat.Ui<TextBox>("Draft").Text="百炼草稿";
                pet.OpenPartners();await Task.Delay(120);
                group=pet.Settings.Ui<StackPanel>("AgentList");
                click(byLabel("使用",1));Choose(pet.Settings,"Dismiss");await Task.Delay(140);
                if(!chat.Expanded){chat.Show(true);await Task.Delay(160);}
                Program.Check(chat.Expanded && chat.Route=="扣子" && pet.Bubble.Recent=="" && chat.Ui<TextBox>("Draft").Text=="","coze separate session");
                chat.Ui<TextBox>("Draft").Text="模拟问题";Press(chat,"Send");
                Program.Check(chat.Ui<Border>("ConsentBox").IsVisible,"coze fee confirmation");
                Press(chat,"AcceptCost");
                for(int i=0;i<40 && pet.Bubble.Recent=="";i++)await Task.Delay(50);
                Program.Check(pet.Bubble.Recent.Contains("扣子模拟回复"),"coze bubble "+chat.Ui<TextBlock>("Status").Text);
                pet.Bubble.Dismiss(true);
                var state=pet.SaveWindow();
                var restored=new Companion(()=>new Slack(new MockSlack()),(login,ct)=>Task.FromResult("no"),storage,startup);
                restored.RestoreWindow(state);
                Program.Check(restored.Chat.Route=="扣子" && restored.Bubble.Recent.Contains("扣子模拟回复"),"cloud worker restore");
                var book=restored.Chat.Partners.Copy();book.Selected=book.Items[0].Slot;
                restored.Chat.UpdatePartners(book);
                Program.Check(restored.Chat.Ui<TextBox>("Draft").Text=="百炼草稿" && restored.Bubble.Recent.Contains("百炼模拟回复"),"resume only this slot");
                book=restored.Chat.Partners.Copy();book.Selected="";restored.Chat.UpdatePartners(book);
                Program.Check(storage.Saved && restored.Chat.Ui<TextBox>("Draft").Text=="原伙伴草稿","original Slack retained");
                restored.Close();
                book=chat.Partners.Copy();book.Selected="";chat.UpdatePartners(book);
                chat.Show(true);await Task.Delay(140);pet.OpenPartners();await Task.Delay(120);
                group=pet.Settings.Ui<StackPanel>("AgentList");
                click(byLabel("＋ Kimi Code",0));await Task.Delay(120);
                Capture(pet.Settings.View,"member.png");
                edits=Find<TextBox>(group,b=>!b.IsReadOnly);
                edits[edits.Count-1].Text="2";
                Find<PasswordBox>(group,b=>true)[0].Password=PlansMock.Fake("kimi-code");
                click(byLabel("保存连接",0));await Task.Delay(100);
                Program.Check(chat.Partners.Items.Count==3 && !chat.Cloud,"add Kimi Code");
                click(byLabel("＋ MiniMax M Plan",0));await Task.Delay(100);
                Find<PasswordBox>(group,b=>true)[0].Password=PlansMock.Fake("m-plan");
                click(byLabel("保存连接",0));await Task.Delay(100);
                Program.Check(chat.Partners.Items.Count==4,"add M Plan");
                click(byLabel("使用",2));Choose(pet.Settings,"Dismiss");await Task.Delay(180);
                Program.Check(chat.Current.Provider=="kimi-code" && chat.Ui<TextBlock>("FeeText").Text.Contains("会员额度"),"plan label");
                var testApi=new PlansMock();chat.Api=()=>new PartnerApi(testApi);
                chat.Ui<TextBox>("Draft").Text="模拟编程问题";Press(chat,"Send");
                Program.Check(testApi.Sent==0 && chat.Ui<Border>("ConsentBox").IsVisible,"plan gate");
                Press(chat,"AcceptCost");await Task.Delay(160);
                Program.Check(testApi.Sent==1 && pet.Bubble.Recent=="模拟文本回复" && storage.LoadPartners().Current.ConsentVersion==Partner.Policy,"member explicit send");
                pet.Bubble.Dismiss(true);chat.Show(true);
                testApi=new PlansMock();
                chat.Ui<TextBox>("Draft").Text="跟进";Press(chat,"Send");await Task.Delay(180);
                Program.Check(testApi.Sent==1 && chat.Current.Count==2 && !chat.Expanded,"consent not repeated");
                pet.Bubble.Dismiss(true);chat.Show(true);
                chat.Ui<TextBox>("Draft").Text="不要发出";Press(chat,"Send");await Task.Delay(120);
                Program.Check(testApi.Sent==1 && chat.Ui<TextBox>("Draft").Text=="不要发出" && chat.Ui<TextBlock>("FeeText").Text.Contains("已达上限"),"hard stop");
                Capture(chat.View,"cap.png");
                var parked=pet.SaveWindow();
                var copy2=new Companion(()=>new Slack(new MockSlack()),(login,ct)=>Task.FromResult("no"),storage,startup);
                copy2.RestoreWindow(parked);
                Program.Check(copy2.Chat.Current.Turns.Count==4 && storage.LoadPartners().Current.Turns.Count==0 && copy2.Chat.Current.Count==2,"volatile turns, persistent attempts");
                copy2.Close();
                book=chat.Partners.Copy();book.Selected="";chat.UpdatePartners(book);
                Program.Check(chat.Ui<TextBox>("Draft").Text=="原伙伴草稿","return to Slack");
                Console.WriteLine("PASS - Kimi Code and M Plan onboarding, first-use confirmation, cancel, cap, isolation and volatile memory.");

                chat.Ui<TextBox>("Draft").Clear();
                chat.Show(true);await Task.Delay(200);
                Program.Check(chat.Expanded && chat.View.IsVisible,"reopen after partner send");
                Console.WriteLine("PASS - UI add both partners, explicit switching, bubbles, encrypted reconnect, draft isolation and Slack retention.");
                chat.Ui<TextBox>("Draft").Text="保留这条草稿";
                Press(chat,"Options");await Task.Delay(180);
                opts=pet.Settings;
                Program.Check(opts.Ui<Button>("RemoveAccess").Content.ToString()=="断开连接…","disconnect in settings");
                Capture(opts.View,"access.png");
                Choose(opts,"RemoveAccess"); await Task.Delay(160);
                Program.Check(opts.Ui<Button>("CancelRemoval").IsKeyboardFocused && !opts.Ui<Button>("Save").IsEnabled,"confirmation defaults to cancel");
                Capture(opts.View,"confirmation.png");
                Choose(opts,"CancelRemoval");
                Program.Check(chat.Active && storage.Saved && chat.Ui<TextBox>("Draft").Text=="保留这条草稿","cancel preserves draft and session");
                Choose(opts,"RemoveAccess");
                var escape=new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(opts.View),Environment.TickCount,Key.Escape);
                escape.RoutedEvent=Keyboard.PreviewKeyDownEvent;
                opts.View.RaiseEvent(escape);
                Program.Check(opts.View.IsVisible && !opts.Ui<Button>("ConfirmRemoval").IsVisible && chat.Active && storage.Saved,"Esc cancels and keeps session");
                Choose(opts,"RemoveAccess"); Choose(opts,"ConfirmRemoval");
                Program.Check(!storage.Saved,"disconnect clears saved access");
                Program.Check(!chat.Active && pet.Bubble.Recent.Length==0 && chat.Ui<TextBox>("Draft").Text=="" && !opts.Ui<Button>("RemoveAccess").IsVisible,"clear on confirmed disconnect");
                Choose(opts,"Dismiss");await Task.Delay(120);
                Program.Check(chat.Ui<Button>("Switch").IsVisible && chat.Ui<Button>("Switch").Content.ToString()=="连接","connect still in composer");
                Press(chat,"Switch");
                Program.Check(chat.Ui<FrameworkElement>("Setup").IsVisible,"connect opens setup");
                Press(chat,"Switch");
                storage.Save(new Grant{Client="12345.67890",Peer="U22222222"});
                pet.Close();
                pet=new Companion(()=>new Slack(new MockSlack()),(login,ct)=>Task.FromResult("unexpected"),storage,startup);
                pet.Show();await Task.Delay(160);
                chat=pet.Chat;Tap(pet);await Task.Delay(250);
                Program.Check(!chat.Active && storage.Saved && !chat.Ui<Button>("Switch").IsVisible && chat.Ui<Button>("Send").Content.ToString()=="重试连接","failed restore offers retry only");
                Press(chat,"Options");await Task.Delay(180);
                opts=pet.Settings;
                Program.Check(opts.Ui<Button>("RemoveAccess").Content.ToString()=="忘记授权…","forget in settings");
                Choose(opts,"RemoveAccess");Choose(opts,"CancelRemoval");
                Program.Check(storage.Saved,"cancel forget preserves credentials");
                Choose(opts,"RemoveAccess");Choose(opts,"ConfirmRemoval");
                Program.Check(!storage.Saved && !chat.Active,"confirmed forget clears access");
                Choose(opts,"Dismiss");
                if(!chat.Expanded)chat.Show(true);
                for(int i=0;i<40 && !chat.Ui<Button>("Switch").IsVisible;i++)await Task.Delay(50);
                Program.Check(chat.Ui<Button>("Switch").IsVisible && chat.Ui<Button>("Switch").Content.ToString()=="连接","confirmed forget restores login");
                Console.WriteLine("PASS - settings-only disconnect and forget, safe cancel, Esc, explicit confirmation, retry and connect.");
                Console.WriteLine("PASS - outside focus, pin/unpin, X, draft, settings focus and persisted pin.");
                Console.WriteLine("PASS - click toggle, taskbar pin and restore, temporary shortcut, key modes, IME guard, settings persistence and defaults.");
                Console.WriteLine("PASS - offline test of real WPF click, compose, connect, send, reply filters, refresh, fold, disconnect. Zero live requests.");
                status=0;
            }
            catch(Exception e){Console.Error.WriteLine(e);}
            finally {pet.Close();app.Shutdown(status);}
        }));
        app.Run();
        System.Windows.Forms.Application.ExitThread();
    }
}
