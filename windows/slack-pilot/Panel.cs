using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using Box = System.Drawing.Rectangle;
using Pixel = System.Drawing.Point;
using Screen = System.Windows.Forms.Screen;

namespace DotDesk.Pilot
{
    internal sealed partial class Panel : IDisposable
    {
        readonly Companion pet;
        readonly Func<Slack> create;
        readonly Func<Login,CancellationToken,Task<string>> authorize;
        readonly TextBox draft,client,peer;
        readonly TextBlock status;
        readonly Button send,toggle,grant,refresh;
        readonly ToggleButton pin;
        readonly FrameworkElement setup,chat;
        readonly SortedDictionary<decimal,Incoming> inbox = new SortedDictionary<decimal,Incoming>();
        CancellationTokenSource session = new CancellationTokenSource();
        Slack bridge;
        string receipt;
        bool ended, connecting, sending, receiving, positioning, checkedSaved, paused, listenOnly;
        bool composing, changing;
        internal bool Expanded { get { return View.IsVisible && View.WindowState!=WindowState.Minimized; } }
        bool ResumeAvailable { get { return !Active && pet.Storage!=null && pet.Storage.Saved; } }
        internal string Account {get{return Active?bridge.Workspace+" · "+bridge.Peer:"";}}
        internal string RemovalAction
        {
            get { return connecting || sending ? null : Active ? "断开连接" : ResumeAvailable ? "忘记授权" : null; }
        }
        internal string ConnectionInfo
        {
            get { return connecting?"正在连接…":sending?"正在发送，完成后可断开":Active?"已连接":ResumeAvailable?"已保存授权，尚未连接":"未连接，可在聊天窗连接"; }
        }
        DateTime retryAfter;
        internal readonly Window View;
        internal int PollMilliseconds = 4000;
        internal bool Active { get { return bridge != null && bridge.Ready; } }
        internal T Ui<T>(string name) where T:class { return (T)View.FindName(name); }

        internal Panel(Companion parent, Func<Slack> factory, Func<Login,CancellationToken,Task<string>> consent)
        {
            pet=parent; create=factory; authorize=consent;LoadPartners();
            using (var data=typeof(Panel).Assembly.GetManifestResourceStream("Panel.xaml"))
                View=(Window)XamlReader.Load(data);
            Ui<ContentControl>("Mini").Content=new Character();
            draft=Ui<TextBox>("Draft"); client=Ui<TextBox>("Client"); peer=Ui<TextBox>("Peer");
            status=Ui<TextBlock>("Status");
            send=Ui<Button>("Send"); toggle=Ui<Button>("Switch"); grant=Ui<Button>("Authorize");
            refresh=Ui<Button>("Refresh");
            setup=Ui<FrameworkElement>("Setup"); chat=Ui<FrameworkElement>("Chat");
            Names();InitCost();
            draft.TextChanged+=delegate {
                if(pendingCost!=null)ClearCost();
                Ui<TextBlock>("Placeholder").Visibility=draft.Text.Length==0 ? Visibility.Visible:Visibility.Collapsed;
                Draw();
            };
            Ui<Button>("Fold").Click+=delegate { Fold(); };
            pin=Ui<ToggleButton>("KeepOpen");
            pin.IsChecked=pet.Storage!=null && pet.Storage.ReadPin();
            pin.Checked+=delegate { SavePin(); };
            pin.Unchecked+=delegate { SavePin(); };
            pin.Click+=delegate {
                if(chat.IsVisible && !draft.IsReadOnly) draft.Focus();
            };
            View.Deactivated+=delegate {
                if(!CanAutoFold) return;
                // Wait until WPF has activated the destination window.
                View.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background,new Action(delegate {
                    if(CanAutoFold && !View.IsActive) Fold();
                }));
            };
            Ui<Button>("Route").Click+=delegate {pet.OpenPartners();};
            Ui<Button>("Options").Click+=delegate {pet.OpenSettings();};
            View.Topmost=pet.Prefs.OnTop;
            View.StateChanged+=delegate {
                if(ended || changing) return;
                if(View.WindowState==WindowState.Minimized) {
                    if(!pet.Prefs.Taskbar) View.Hide();
                    return;
                }
                if(!pet.VisiblePet) pet.Display();
                CheckSaved();
                View.Dispatcher.BeginInvoke(new Action(delegate {
                    if(Expanded && !ended) {Position();if(chat.IsVisible) draft.Focus();}
                }));
            };
            View.SourceInitialized+=delegate {
                HwndSource.FromHwnd(new WindowInteropHelper(View).Handle).AddHook(Composition);
            };
            draft.LostKeyboardFocus+=delegate {composing=false;};
            toggle.Click+=delegate {
                if(Cloud || Active || ResumeAvailable) return;
                if(connecting) {
                    Cancel();
                    session=new CancellationTokenSource();
                    connecting=false;
                    Tell("已取消连接，草稿已保留。");
                }
                else Setup(setup.Visibility!=Visibility.Visible);
            };
            grant.Click+=async delegate { await Connect(); };
            send.Click+=async delegate {
                if (Cloud){await AskPartner();return;}
                if (connecting) return;
                if (ResumeAvailable) { await Connect(true); return; }
                if (!Active) { Setup(true); return; }
                await Send();
            };
            Ui<Button>("Pause").Click+=delegate { paused=true; Tell("正在结束查收…"); };
            refresh.Click+=async delegate { await Receive(); };
            Ui<Button>("Listen").Click+=async delegate {
                if(Cloud || !Active || receiving || sending || Throttled()) return;
                listenOnly=true;
                receipt=(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()/1000m).ToString("F6",System.Globalization.CultureInfo.InvariantCulture);
                inbox.Clear();
                await Receive();
            };
            View.PreviewKeyDown+=delegate(object sender, KeyEventArgs e) {
                if (!draft.IsKeyboardFocusWithin || !composing)
                {
                    if(e.Key==Key.Escape) { e.Handled=true; if(pendingCost!=null){ClearCost();draft.Focus();}else Fold(); return; }
                }
                if (!draft.IsKeyboardFocusWithin || composing || e.Key!=Key.Enter) return;
                if (Keyboard.Modifiers==ModifierKeys.Shift)
                {
                    e.Handled=true;
                    if(!draft.IsReadOnly && !e.IsRepeat)
                    {
                        int index=draft.SelectionStart;
                        draft.SelectedText=Environment.NewLine;
                        draft.Select(index+Environment.NewLine.Length,0);
                    }
                    return;
                }
                if(!SendKey(pet.Prefs.Enter,Keyboard.Modifiers)) return;
                e.Handled=true;
                if(!e.IsRepeat && (Cloud || Active) && send.IsEnabled)
                    send.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            };
            View.Closing+=delegate(object sender, System.ComponentModel.CancelEventArgs e) {
                if (!ended) {e.Cancel=true; Fold();}
            };
            View.SizeChanged+=delegate { Position(); };
            Draw();if(Cloud)ShowRoute();
        }

        internal void Names()
        {
            string name=Damaged?"未连接":Current==null?pet.Routine.Name:Current.Name;
            Ui<Button>("Route").Content=Route+"  ›";
            System.Windows.Automation.AutomationProperties.SetName(draft,"发送给 "+name+" · "+Route);
            Ui<TextBlock>("PetName").Text=name;
            Ui<TextBlock>("PetName").ToolTip=name;
            Ui<Button>("Route").ToolTip=Current!=null && Current.Direct?Current.Target+" · 智能体中心":"智能体中心";
            Ui<TextBlock>("Placeholder").Text="想和"+name+"说点什么？";
            Ui<CheckBox>("Mention").Content="@"+(name.Length<=6?name:name.Substring(0,5)+"…");
            View.Title=name+(Cloud?" · "+Route:" · Slack 私信试验");
        }

        bool CanAutoFold
        {
            get {
                return !ended && !changing && Expanded && pin.IsChecked!=true && pet.Settings==null &&
                    !pet.UsingMenu && !(connecting && setup.IsVisible);
            }
        }
        void SavePin()
        {
            if(pet.Storage==null) return;
            try { pet.Storage.WritePin(pin.IsChecked==true); return; }
            catch(System.IO.IOException) {} catch(UnauthorizedAccessException) {}
            Tell("固定状态仅本次有效，未能保存到本机。",true);
        }

        IntPtr Composition(IntPtr hwnd,int message,IntPtr wp,IntPtr lp,ref bool handled)
        {
            // Let the IME own Enter while selecting Chinese candidates.
            if(message==0x10D) composing=true;
            else if(message==0x10E) composing=false;
            return IntPtr.Zero;
        }
        internal static bool SendKey(bool enter,ModifierKeys modifiers)
        {
            return modifiers==ModifierKeys.Control || (enter && modifiers==ModifierKeys.None);
        }
        internal void Toggle()
        {
            if (Expanded) Fold(); else Show(true);
        }
        internal void Fold()
        {
            if(ended || changing) return;
            ClearCost();
            changing=true;
            try
            {
                if(pet.Prefs.Taskbar)
                {
                    View.ShowActivated=false;
                    View.WindowState=WindowState.Minimized;
                    if(!View.IsVisible) View.Show();
                }
                else
                {
                    View.Hide();
                    if(View.WindowState!=WindowState.Normal) View.WindowState=WindowState.Normal;
                }
            }
            finally {changing=false;pet.PlaceSpeech();}
        }
        internal void ApplyOptions()
        {
            View.Topmost=pet.Prefs.OnTop;
            View.ShowInTaskbar=pet.Prefs.Taskbar;
            View.ResizeMode=pet.Prefs.Taskbar?ResizeMode.CanMinimize:ResizeMode.NoResize;
            Draw();
            if(!Expanded) Fold();
        }

        void Draw()
        {
            string guide=pet.Prefs.Enter?"Enter 发送   Shift + Enter 换行":"Ctrl + Enter 发送   Enter 换行";
            Billing();
            if(Cloud){DrawPartner(guide);return;}
            Ui<TextBlock>("Keys").Text=guide;
            Ui<TextBlock>("ComposeKeys").Text=Active?guide:"";
            send.ToolTip=Active?guide:"连接 Slack 后可发送";
            bool form=setup.Visibility==Visibility.Visible;
            toggle.Visibility=Active || ResumeAvailable ? Visibility.Collapsed : Visibility.Visible;
            toggle.Content=connecting?"取消":form?"返回":"连接";
            if(pet.Settings!=null) pet.Settings.RefreshConnection();
            send.Content=connecting?"连接中…":ResumeAvailable?"重试连接":!Active?"连接 Slack":sending?"发送中…":"发送";
            send.IsEnabled=!connecting && !sending && !receiving && (!Active || !String.IsNullOrWhiteSpace(draft.Text));
            draft.IsReadOnly=sending;
            Ui<CheckBox>("Mention").Visibility=Active?Visibility.Visible:Visibility.Collapsed;
            Ui<CheckBox>("Mention").IsEnabled=!sending;
            Ui<CheckBox>("Remember").IsEnabled=grant.IsEnabled=client.IsEnabled=peer.IsEnabled=!connecting;
            Ui<Button>("Pause").Visibility=receiving?Visibility.Visible:Visibility.Collapsed;
            refresh.Visibility=(receipt==null || sending || receiving)?Visibility.Collapsed:Visibility.Visible;
            Ui<Button>("Listen").Visibility=Active && receipt==null && !receiving && !sending?Visibility.Visible:Visibility.Collapsed;
            Ui<TextBlock>("Keys").Visibility=Active?Visibility.Collapsed:Visibility.Visible;
        }
        void Tell(string message,bool error=false)
        {
            status.Text=message+(Active && bridge.StorageError?" 授权保存失败，退出后需重新连接。":"");
            status.Foreground=error?Brushes.Sienna:Brushes.DimGray;
            Draw();
        }
        void Setup(bool value)
        {
            setup.Visibility=value?Visibility.Visible:Visibility.Collapsed;
            chat.Visibility=value?Visibility.Collapsed:Visibility.Visible;
            Tell(value?"授权只建立连接，不会自动发送草稿。":"未连接 · 草稿仅在本次运行中保留。");
            if (value) client.Focus(); else draft.Focus();
        }

        async void CheckSaved()
        {
            if(Cloud || checkedSaved) return;
            checkedSaved=true;
            if(ResumeAvailable) await Connect(true);
        }
        internal void Show(bool focus)
        {
            if (ended || !pet.VisiblePet) return;
            pet.HideReminder();if(pet.Motion!=null && pet.Motion.Sleeping)pet.Motion.Rest(false);
            if (!Expanded)
            {
                changing=true;
                try {
                    View.Opacity=0; View.ShowActivated=focus;
                    View.WindowState=WindowState.Normal;
                    if(!View.IsVisible) View.Show();
                    View.UpdateLayout(); Position(); View.Opacity=1;
                }
                finally {changing=false;}
            }
            CheckSaved();
            if (focus)
            {
                View.Activate();
                if (chat.Visibility==Visibility.Visible) Keyboard.Focus(draft);
                else if (!connecting) Keyboard.Focus(client);
            }
        }

        internal static Pixel Place(Box p, System.Drawing.Size s, Box work, int gap)
        {
            int left=p.Left-work.Left, right=work.Right-p.Right;
            int x=left>=right?p.Left-s.Width-gap:p.Right+gap;
            int y=p.Bottom-s.Height;
            if (Math.Max(left,right)<s.Width+gap)
            {
                x=p.Left+(p.Width-s.Width)/2;
                y=p.Top-work.Top>=work.Bottom-p.Bottom ? p.Top-gap-s.Height:p.Bottom+gap;
            }
            return Desktop.Constrain(new Pixel(x,y),s,work);
        }
        internal void Position()
        {
            if (!ended && !Expanded) pet.PlaceSpeech();
            if (positioning || ended || !Expanded || pet.Anchor==IntPtr.Zero) return;
            positioning=true;
            try
            {
                var handle=new WindowInteropHelper(View).Handle;
                var work=Screen.FromHandle(pet.Anchor).WorkingArea;
                var p=Desktop.Rect(pet.Anchor);
                var gap=(int)(Desktop.GetDpiForWindow(pet.Anchor)*0.08);
                for(int i=0;i<2;i++)
                    Desktop.Move(handle,Place(p,Desktop.Rect(handle).Size,work,gap));
            }
            finally { positioning=false;pet.PlaceSpeech(); }
        }

        async Task Connect(bool restore=false)
        {
            if (Cloud || connecting || Active) return;
            var ct=session.Token;
            Slack next=null;
            try
            {
                connecting=true;
                next=create();
                if(restore)
                {
                    Tell("正在核对上次授权的工作区和私信…");
                    Grant saved=pet.Storage.Load();
                    client.Text=saved.Client; peer.Text=saved.Peer;
                    await next.Restore(pet.Storage,saved,ct);
                }
                else
                {
                    var login=new Login(client.Text.Trim(),peer.Text.Trim());
                    Tell("请在系统浏览器核对工作区和权限，授权后回到这里。");
                    string code=await authorize(login,ct);
                    ct.ThrowIfCancellationRequested();
                    await next.Bind(login,code,ct,Ui<CheckBox>("Remember").IsChecked==true?pet.Storage:null);
                }
                ct.ThrowIfCancellationRequested();
                bridge=next; next=null;
                connecting=false;
                Setup(false);
                Tell(restore?"已恢复连接 · 可以直接发送私信。":"已连接 · 请先在设置核对工作区和成员 ID。");
                Position();
            }
            catch (Exception ex)
            {
                if (ct.IsCancellationRequested) return;
                connecting=false;
                Tell(Friendly(ex,restore?"恢复失败，可重试或在设置中忘记授权后重新连接。":"授权未完成，请检查网络和浏览器后重试。"),true);
            }
            finally { if (next!=null) next.Dispose(); }
        }

        internal bool DisconnectFromSettings(string expected)
        {
            if(Cloud || ended || expected==null || expected!=RemovalAction) return false;
            if(pet.Storage!=null && !pet.Storage.Forget()) return false;
            Cancel();
            session=new CancellationTokenSource();
            connecting=sending=receiving=false;
            pet.Bubble.Clear();if(pet.Worker!=null)pet.Worker.Send("clear");
            draft.Text=peer.Text=client.Text="";
            receipt=null; inbox.Clear(); Ui<CheckBox>("Mention").IsChecked=false;
            Setup(false);
            Tell("已断开本机连接，已清空草稿和回复。Slack 消息已保留。");
            return true;
        }

        static string Friendly(Exception ex,string fallback)
        {
            var known=ex as PilotError;
            return known==null ? fallback : known.Message;
        }

        bool Throttled()
        {
            var seconds=(int)Math.Ceiling((retryAfter-DateTime.UtcNow).TotalSeconds);
            if(seconds<=0) return false;
            Tell("Slack 限流，请在 "+seconds+" 秒后再试。",true); return true;
        }

        void Backoff(Exception ex)
        {
            var issue=ex as PilotError;
            if(issue!=null && issue.Backoff>0)
                retryAfter=DateTime.UtcNow.AddSeconds(issue.Backoff);
        }

        async Task Send()
        {
            if (Cloud || !Active || sending || receiving || Throttled()) return;
            if (draft.Text.Length>2000) { Tell("一次最多 2000 个字符，请分段发送。",true); return; }
            var ct=session.Token;
            sending=true;
            Tell("正在发送到指定的 Slack 私信…");
            try
            {
                var stamp=await bridge.Send(draft.Text,ct,Ui<CheckBox>("Mention").IsChecked==true);
                ct.ThrowIfCancellationRequested();
                listenOnly=false;
                receipt=stamp; inbox.Clear(); Ui<CheckBox>("Mention").IsChecked=false;
                pet.Bubble.Dismiss(false);
                draft.Text="";
                sending=false;
                if(pin.IsChecked!=true) Fold();
                await Receive();
            }
            catch(Exception ex)
            {
                if (ct.IsCancellationRequested) return;
                sending=false; Backoff(ex);
                Tell(Friendly(ex,"发送结果未知，请先在 Slack 核对，避免重复发送。"),true);
            }
        }

        async Task Receive()
        {
            if (Cloud || !Active || receiving || sending || receipt==null || Throttled()) return;
            paused=false; receiving=true;
            if(!Expanded)pet.Bubble.WaitForReply();
            var ct=session.Token;
            bool updated=false;
            var clock=Stopwatch.StartNew();
            Tell(listenOnly?"正在等小皮的新私信 · 最多两分钟，不发送消息。":bridge.AppMarked?"Slack 已投递 · 带应用标记，等小皮回复中。":"Slack 已投递 · 等小皮回复中，可先收起。");
            try
            {
                do
                {
                    // Poll for this request only. Never fetch older chats or other channels.
                    foreach (bool inThread in new[] {false,true})
                    {
                        if(paused || (listenOnly && inThread)) break;
                        List<Incoming> batch;
                        try { batch=await bridge.Receive(receipt,inThread,ct); }
                        catch(Exception err)
                        {
                            if(!updated || ct.IsCancellationRequested) throw;
                            Backoff(err);
                            break;
                        }
                        ct.ThrowIfCancellationRequested();
                        foreach (var msg in batch)
                        {
                            Incoming old;
                            if (inbox.TryGetValue(msg.Stamp,out old) && old.Text==msg.Text) continue;
                            inbox[msg.Stamp]=msg; updated=true;
                        }
                    }
                    if (updated)
                    {
                        var lines=new List<string>();string source="消息";
                        foreach (var msg in inbox.Values)
                        {
                            string label=msg.Thread?"线程回复":"新私信";
                            source=inbox.Count==1?label:"消息";
                            lines.Add(inbox.Count==1?msg.Text:label+"  ·  "+msg.Text);
                        }
                        if(!paused)pet.Bubble.Arrive(pet.Routine.Name+" · Slack "+source,String.Join("\n\n",lines));
                        pet.Wave();
                        break;
                    }
                    for(int waited=0;!paused && waited<PollMilliseconds;waited+=200)
                        await Task.Delay(Math.Min(200,PollMilliseconds-waited),ct);
                    if(paused) break;
                } while (clock.Elapsed<TimeSpan.FromSeconds(120));
                receiving=false;pet.Bubble.StopWaiting();
                if(!updated && !Expanded && !paused) pet.Note("暂未收到新消息");
                if(listenOnly) receipt=null;
                Tell(paused?"已暂停 · 可以继续查收或发新消息。":updated?pet.Routine.Name+"发来新消息 · 可以继续输入。":
                    listenOnly?"暂未收到小皮的新私信。":inbox.Count!=0?"没有更新的消息。":"Slack 已投递，暂未收到小皮的消息。点「查收回复」不会重发。");
            }
            catch(Exception ex)
            {
                if (ct.IsCancellationRequested) return;
                receiving=false;pet.Bubble.StopWaiting();if(!Expanded)pet.Note("查收失败，请打开聊天查看"); Backoff(ex);
                if(listenOnly) receipt=null;
                Tell((listenOnly?"":"已发送。")+Friendly(ex,"查收失败，可稍后再查。"),true);
            }
        }

        void Cancel()
        {
            session.Cancel(); session.Dispose();
            if(bridge!=null) bridge.Dispose();
            bridge=null;
        }

        public void Dispose()
        {
            if (ended) return;
            ended=true; Cancel(); View.Close();
        }
    }
}
