using System;
using System.IO;
using System.Diagnostics;
using System.Threading;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using System.Windows.Controls;
using System.Windows.Forms;
using System.Text;
using System.Globalization;
using CheckBox=System.Windows.Controls.CheckBox;
using Button=System.Windows.Controls.Button;
namespace DotDesk.Pilot
{
    // The parent owns the pet, timers, global shortcut and a volatile resume buffer.
    // The worker owns all WPF windows. There is no listener, named endpoint or disk spool.
    internal sealed class WindowLink : IDisposable
    {
        readonly Companion pet;
        readonly bool preview;
        Process child;
        BinaryWriter input;
        byte[] resume=new byte[0];
        int sequence;
        bool stopped;
        internal bool Chat,Settings,Speaking;
        internal bool HasMemory{get{return resume.Length!=0;}}
        internal Process Child {get{return child;}}
        [DllImport("user32.dll")]static extern bool AllowSetForegroundWindow(int pid);
        internal WindowLink(Companion owner,bool offline){pet=owner;preview=offline;}
        void Launch(){
            var info=new ProcessStartInfo(typeof(Companion).Assembly.Location,
                "--windows "+pet.Handle.ToInt64()+" "+(preview?"preview":"local")){
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true};
            var p=Process.Start(info);
            child=p;
            input=new BinaryWriter(p.StandardInput.BaseStream);
            ThreadPool.QueueUserWorkItem(delegate{Read(p);});
            input.Write(resume.Length);input.Write(resume);
            input.Flush();
        }
        void Read(Process p){
            try{
                var stream=new BinaryReader(p.StandardOutput.BaseStream);
                while(true){
                    string status=stream.ReadString();
                    byte[] state=null;
                    if(status.StartsWith("park ")){
                        int n=stream.ReadInt32();
                        if(n<0 || n>16777216)break;
                        state=stream.ReadBytes(n);
                        if(state.Length!=n)break;
                    }
                    pet.Dispatcher.BeginInvoke(new Action(()=>Report(p,status,state)));
                }
            }catch(IOException){}catch(ObjectDisposedException){}
            finally{
                pet.Dispatcher.BeginInvoke(new Action(delegate{
                    if(child==p){Detach();pet.Note("窗口已关闭，请重新打开");}
                    p.StandardOutput.Dispose();p.Dispose();
                }));
            }
        }
        void Report(Process p,string status,byte[] state){
            if(p!=child || stopped)return;
            if(state!=null){
                // A click received after the worker's idle check cancels retirement.
                if(status!="park "+sequence)return;
                Array.Clear(resume,0,resume.Length);resume=state;Detach();return;
            }
            if(status.StartsWith("state ")){
                Chat=status[6]=='1';Settings=status[7]=='1';Speaking=status[8]=='1';
                if(pet.Marked!=(status[9]=='1'))pet.Badge(status[9]=='1');
                if(Chat || Settings || Speaking)pet.HideReminder();
            }else if(status.StartsWith("save ") || status.StartsWith("wipe ")){
                pet.ClearRequested=status.StartsWith("wipe ");pet.Reload(int.Parse(status.Substring(5)));
            }else if(status=="clear"){
                Array.Clear(resume,0,resume.Length);resume=new byte[0];pet.Badge(false);
            }else if(status=="display")pet.Display();
            else if(status=="wave")pet.Wave();
            else if(status.StartsWith("note "))pet.Note(status.Substring(5));
        }
        bool lastSilent;
        internal void SyncFocus(){if(child!=null && lastSilent!=pet.Silent)Command("sync");}
        internal void Command(string action,bool open=false){
            if(stopped || (!open && child==null))return;
            try{
                if(child==null)Launch();
                if(open){pet.HideReminder();AllowSetForegroundWindow(child.Id);}
                input.Write(++sequence);
                input.Write(pet.Hotkey.Value);
                input.Write(pet.Width);
                input.Write(pet.Summary);
                lastSilent=pet.Silent;input.Write(lastSilent);
                input.Write(!open && pet.UsingMenu);
                input.Write(action);
                input.Flush();
            }catch(Exception){Detach();pet.Note("暂时无法打开窗口，请重试");}
        }
        void Detach(){
            child=null;
            Chat=Settings=Speaking=false;
            try{if(input!=null)input.Dispose();}catch(IOException){}
            input=null;
        }
        public void Dispose(){stopped=true;Detach();Array.Clear(resume,0,resume.Length);}
    }

    internal sealed class WindowWorker
    {
        readonly BinaryWriter output=new BinaryWriter(Console.OpenStandardOutput());
        readonly BinaryReader input=new BinaryReader(Console.OpenStandardInput());
        readonly Dispatcher dispatcher=Dispatcher.CurrentDispatcher;
        Companion pet;
        int sequence,rest;
        string status="";
        bool preview,parking,closing;
        internal bool UsingMenu,Silent;
        internal string Summary;
        internal int CurrentKey;
        [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out int pid);
        [DllImport("kernel32.dll")]static extern bool GetNamedPipeClientProcessId(IntPtr handle,out int pid);
        [DllImport("kernel32.dll")]static extern IntPtr GetStdHandle(int n);
        internal static void Run(string[] args){
            long h;int pid,owner;
            if(args.Length!=3 || !long.TryParse(args[1],out h) || (args[2]!="preview" && args[2]!="local"))return;
            var handle=new IntPtr(h);
            if(GetWindowThreadProcessId(handle,out pid)==0 || !GetNamedPipeClientProcessId(GetStdHandle(-10),out owner) || pid!=owner)return;
            try{
                using(var p=Process.GetProcessById(pid))
                    if(!String.Equals(p.MainModule.FileName,typeof(Companion).Assembly.Location,StringComparison.OrdinalIgnoreCase))return;
            }catch(Exception){return;}
            var w=new WindowWorker{preview=args[2]=="preview"};
            w.Start(handle);
        }
        void Start(IntPtr anchor){
            try{
                int length=input.ReadInt32();
                if(length<0 || length>16777216)return;
                byte[] snapshot=input.ReadBytes(length);
                pet=Companion.Create(preview,this);
                pet.Anchor=anchor;
                if(length>0)pet.RestoreWindow(snapshot);
                Array.Clear(snapshot,0,length);
                if(preview){
                    pet.Chat.Ui<Button>("Switch").IsEnabled=false;
                    pet.Chat.Ui<Button>("Route").IsEnabled=false;
                    pet.Chat.Ui<Button>("Options").IsEnabled=false;
                    pet.Chat.Ui<Button>("Send").IsEnabled=false;
                }
                var check=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(200)};
                check.Tick+=delegate{Check();};check.Start();
                new Thread(Read){IsBackground=true}.Start();
                Dispatcher.Run();
                check.Stop();
            }catch(IOException){}finally{closing=true;if(pet!=null)pet.Close();}
        }
        void Read(){
            try{
                for(;;){
                    int serial=input.ReadInt32(),key=input.ReadInt32(),width=input.ReadInt32();
                    string summary=input.ReadString();bool silent=input.ReadBoolean(),menu=input.ReadBoolean();
                    string action=input.ReadString();
                    dispatcher.BeginInvoke(new Action(delegate{
                        sequence=serial;CurrentKey=key;pet.Width=width;Summary=summary;Silent=silent;UsingMenu=menu;
                        if(parking || (action!="move" && action!="sync")){rest=0;parking=false;}
                        pet.Control(action,preview);Check();
                    }));
                }
            }catch(IOException){}finally{dispatcher.BeginInvokeShutdown(DispatcherPriority.Send);}
        }
        internal void Send(string text){
            if(closing)return;
            try{output.Write(text);output.Flush();}catch(IOException){closing=true;dispatcher.BeginInvokeShutdown(DispatcherPriority.Send);}
        }
        void Check(){
            if(closing || sequence==0)return;
            string next="state "+(pet.ChatOpen?"1":"0")+(pet.Settings!=null?"1":"0")+(pet.Speaking?"1":"0")+(pet.Marked?"1":"0");
            if(status!=next){Send(next);status=next;}
            if(pet.ChatOpen || pet.Settings!=null || pet.Speaking || pet.Prefs.Taskbar || (pet.ActivePanel!=null && pet.Chat.KeepAlive)){rest=0;return;}
            if(parking || ++rest<11)return;
            parking=true;
            var bytes=pet.SaveWindow();
            try{
                output.Write("park "+sequence);output.Write(bytes.Length);output.Write(bytes);output.Flush();
            }catch(IOException){dispatcher.BeginInvokeShutdown(DispatcherPriority.Send);}
            finally{Array.Clear(bytes,0,bytes.Length);}
        }
    }

    internal sealed partial class Panel
    {
        internal bool KeepAlive{get{return connecting || sending || receiving || (Active && (bridge.StorageError || pet.Storage==null || !pet.Storage.Saved));}}
        internal void Export(BinaryWriter b){
            SaveSlots(b);b.Write(draft.Text);b.Write(client.Text);b.Write(peer.Text);
            b.Write(Ui<CheckBox>("Mention").IsChecked==true);b.Write(Ui<CheckBox>("Remember").IsChecked==true);
            b.Write(receipt??"");b.Write(retryAfter.ToBinary());
            b.Write(inbox.Count);
            foreach(var x in inbox.Values){b.Write(x.Stamp);b.Write(x.Thread);b.Write(x.Text);}
        }
        internal void Import(BinaryReader b){
            LoadSlots(b);draft.Text=b.ReadString();draft.CaretIndex=draft.Text.Length;
            client.Text=b.ReadString();peer.Text=b.ReadString();
            Ui<CheckBox>("Mention").IsChecked=b.ReadBoolean();Ui<CheckBox>("Remember").IsChecked=b.ReadBoolean();
            receipt=b.ReadString();if(receipt.Length==0)receipt=null;
            retryAfter=DateTime.FromBinary(b.ReadInt64());
            int count=b.ReadInt32();
            for(int i=0;i<count;i++){
                var x=new Incoming{Stamp=b.ReadDecimal(),Thread=b.ReadBoolean(),Text=b.ReadString()};
                inbox[x.Stamp]=x;
            }
            if(!SameSlot){draft.Clear();receipt=null;inbox.Clear();}
            Draw();
        }
    }

    internal sealed partial class Companion
    {
        internal WindowLink Link;
        internal WindowWorker Worker;
        internal IntPtr Anchor;
        [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);
        internal bool VisiblePet {get{return Worker==null?IsVisible:IsWindowVisible(Anchor);}}
        internal bool HasSettings {get{return Link==null?Settings!=null:Link.Settings;}}
        internal int CurrentKey {get{return Worker==null?Hotkey.Value:Worker.CurrentKey;}}
        internal bool Silent {get{return locked || DateTime.Now<focusEnd;}}
        internal bool Register(int key){
            if(Worker==null)return Hotkey.Set(key);
            if(key==CurrentKey)return true;
            using(var probe=new Shortcut(Handle))return probe.Set(key);
        }
        internal void Reload(int size){
            if(Storage==null)return;
            DesiredKey=Storage.ReadKey();Routine=Storage.ReadRoutine();
            Apply(Storage.ReadPrefs(),size);
            if(!Hotkey.Set(DesiredKey))Note("快捷键被占用，请在设置中更换");
        }
        internal byte[] SaveWindow(){
            using(var m=new MemoryStream())using(var b=new BinaryWriter(m)){
                b.Write(ActivePanel!=null);
                if(ActivePanel!=null)Chat.Export(b);
                b.Write(Marked);b.Write(speech==null?"":speech.Source);b.Write(speech==null?"":speech.Recent);
                b.Flush();return m.ToArray();
            }
        }
        internal void RestoreWindow(byte[] data){
            using(var b=new BinaryReader(new MemoryStream(data))){
                if(b.ReadBoolean())Chat.Import(b);
                Marked=b.ReadBoolean();string source=b.ReadString(),recent=b.ReadString();
                if(ActivePanel!=null && !Chat.SameSlot){Marked=false;return;}
                if(recent.Length>0){Bubble.Source=source;Bubble.Recent=recent;Bubble.Unread=Marked;}
            }
        }
        internal void Control(string action,bool preview){
            if(action=="pet-top"){PetTop=Storage==null || Storage.PetTop();if(Settings!=null)Settings.RefreshPetTop();return;}
            if(action=="move"){Reposition();return;}
            if(action=="sync"){if(Silent && Speaking)Bubble.Dismiss(false);return;}
            if(action=="hide"){if(ActivePanel!=null)Chat.Fold();if(Speaking)Bubble.Dismiss(false);return;}
            if(action=="mute"){if(Speaking)Bubble.Dismiss(false);return;}
            if(action=="taskbar"){Chat.ApplyOptions();return;}
            if(Settings!=null){Settings.View.Activate();if(action=="report")Settings.GoToReport();if(action=="partners")Settings.GoPartners();return;}
            if((action=="partners" || action=="report" || action=="settings") && !preview){
                if(Storage!=null){Routine=Storage.ReadRoutine();Book=Storage.LoadAlbum();}
                if(action=="partners")OpenPartners();else if(action=="report")OpenReport();else OpenSettings();return;
            }
            if(action=="recent"){ReadLast();return;}
            if(action=="show")Chat.Show(true);
            if(action=="toggle")Chat.Toggle();
        }
    }
}
