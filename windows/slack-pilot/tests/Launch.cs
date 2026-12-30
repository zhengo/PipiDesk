using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

// Run this probe in a clean Windows test profile. It never reads a saved link,
// moves the hardware pointer, takes a desktop screenshot or clicks another app.
internal static class Launch
{
    delegate bool Visitor(IntPtr hwnd, IntPtr state);

    [StructLayout(LayoutKind.Sequential)] struct Rect { internal int L,T,R,B; }
    [StructLayout(LayoutKind.Sequential)] struct Point { internal int X,Y; }

    [DllImport("user32.dll")] static extern bool EnumThreadWindows(int thread, Visitor visitor, IntPtr state);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int GetWindowText(IntPtr h, StringBuilder name, int count);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Rect r);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int msg, IntPtr wp, IntPtr lp);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int index);

    [DllImport("user32.dll")]static extern IntPtr GetWindow(IntPtr h,uint cmd);
    [DllImport("user32.dll")]static extern IntPtr GetAncestor(IntPtr h,uint flags);
    [DllImport("user32.dll")]static extern int GetSystemMetrics(int index);
    static bool Covered(IntPtr view,IntPtr hit){
        IntPtr root=GetAncestor(hit,2);
        for(var w=GetWindow(view,3);w!=IntPtr.Zero;w=GetWindow(w,3))if(w==root)return true;
        return false;
    }
    static IntPtr Owned(Process p, bool pet)
    {
        IntPtr result = IntPtr.Zero;
        p.Refresh();
        foreach (ProcessThread thread in p.Threads)
        {
            EnumThreadWindows(thread.Id, delegate(IntPtr hwnd, IntPtr state) {
                if (!IsWindowVisible(hwnd)) return true;
                var title = new StringBuilder(80);
                GetWindowText(hwnd, title, 80);
                bool overlay = (GetWindowLong(hwnd, -20) & 0x08000000) != 0;
                if (title.ToString() != (pet ? "小皮 · PipiDesk" : "小皮 · Slack 私信试验") || overlay != pet) return true;
                result = hwnd;
                return false;
            }, IntPtr.Zero);
            if (result != IntPtr.Zero) break;
        }
        return result;
    }

    static IntPtr WaitFor(Process p, bool pet)
    {
        for (int i = 0; i < 80 && !p.HasExited; i++)
        {
            var found = Owned(p,pet);
            if (found != IntPtr.Zero) return found;
            Thread.Sleep(75);
        }
        throw new InvalidOperationException(pet ? "Startup failed" : "Input panel missing");
    }

    static void Close(IntPtr hwnd)
    {
        if (hwnd != IntPtr.Zero) PostMessage(hwnd, 0x10, IntPtr.Zero, IntPtr.Zero);
    }

    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window, IntPtr after,int x,int y,int width,int height,uint flags);
    static int Main(string[] args)
    {
        bool hadProfile=Directory.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DotDeskSlack"));
        var exe = new ProcessStartInfo(Path.GetFullPath(args[0])) { UseShellExecute = false, Arguments="--offline-preview" };
        using (Process first = Process.Start(exe))
        {
            try
            {
                IntPtr hwnd = WaitFor(first,true);
                // Keep the test window away from the notification area and system toasts.
                Thread.Sleep(480);
                for(int j=0;j<50 && (GetWindowLong(hwnd,-20)&8)==0;j++)Thread.Sleep(100);
                if((GetWindowLong(hwnd,-20)&8)==0)throw new Exception("Pet must start topmost before positioning: "+GetWindowLong(hwnd,-20).ToString("X"));
                Console.WriteLine("OK - pet topmost at launch");
                Rect r=new Rect();Point mid=new Point();
                for(int trial=0;trial<6;trial++){
                    if(!SetWindowPos(hwnd,IntPtr.Zero,trial==0?250:(GetSystemMetrics(0)-230)*trial/6,trial==0?290:trial%2==1?GetSystemMetrics(1)-355:110,0,0,0x15))throw new Exception("Could not position preview");
                    Thread.Sleep(600);
                    if(!GetWindowRect(hwnd,out r) || GetForegroundWindow()==hwnd)throw new Exception("Passive startup failed");
                    mid=new Point{X=(r.L+r.R)/2,Y=(r.T+r.B)/2};
                    var hit=WindowFromPoint(mid);
                    bool centerOk=hit==hwnd;
                    if(!centerOk)Console.WriteLine("origin={0},{1}, null={2}, styles={3:X}, visible={4}",r.L,r.T,hit==IntPtr.Zero,GetWindowLong(hwnd,-20),IsWindowVisible(hwnd));
                    bool cornerOk=WindowFromPoint(new Point{X=r.L+1,Y=r.T+1})!=hwnd;
                    Console.WriteLine("Pet surface {0}x{1}, center={2}, transparent={3}",r.R-r.L,r.B-r.T,centerOk,cornerOk);
                    if(!cornerOk)throw new Exception("Opaque corner");
                    if(centerOk)break;
                    if(!Covered(hwnd,hit))throw new Exception("Center is not opaque");
                    Console.WriteLine("Center covered by a higher window");
                    if(trial==5)throw new Exception("All preview locations are covered");
                }
                Console.WriteLine("OK - unpacked executable, passive startup, opaque center, transparent corners");
                using (Process second = Process.Start(exe))
                    if (!second.WaitForExit(5000) || second.ExitCode != 0 || first.HasExited)
                        throw new Exception("Single instance failed");
                if (first.HasExited) throw new Exception("Exited early");
                Thread.Sleep(300);
                first.Refresh();Console.WriteLine("IDLE working={0:F2} MiB, private={1:F2} MiB",first.WorkingSet64/1048576d,first.PrivateMemorySize64/1048576d);
                IntPtr center = new IntPtr(((mid.Y-r.T)<<16) | (mid.X-r.L));
                PostMessage(hwnd,0x0201,new IntPtr(1),center);
                PostMessage(hwnd,0x0202,IntPtr.Zero,center);
                for(int loop=0;loop<3;loop++){
                    if(loop>0){
                        PostMessage(hwnd,0x0201,new IntPtr(1),center);
                        PostMessage(hwnd,0x0202,IntPtr.Zero,center);
                    }
                    Process worker=null;
                    for(int t=0;t<60 && worker==null;t++){
                        Thread.Sleep(80);
                        foreach(var candidate in Process.GetProcessesByName(first.ProcessName)){
                            try{
                                if(candidate.Id!=first.Id && candidate.MainModule.FileName==exe.FileName &&
                                    Owned(candidate,false)!=IntPtr.Zero){worker=candidate;break;}
                            }catch(Exception){}
                            candidate.Dispose();
                        }
                    }
                    if(worker==null)throw new Exception("No visible window worker");
                    using(worker){
                        // Hold the discovered child process handle until exit status has been read.
                        if(worker.Handle==IntPtr.Zero)throw new Exception("Window process handle unavailable");
                        Thread.Sleep(330);first.Refresh();worker.Refresh();
                        Console.WriteLine("OPEN {0} working={1:F2} MiB, private={2:F2} MiB",loop,(first.WorkingSet64+worker.WorkingSet64)/1048576d,(first.PrivateMemorySize64+worker.PrivateMemorySize64)/1048576d);
                        if(loop==1){PostMessage(hwnd,0x0201,new IntPtr(1),center);PostMessage(hwnd,0x0202,IntPtr.Zero,center);}
                        else Close(Owned(worker,false));
                        if(!worker.WaitForExit(8000) || first.HasExited || worker.ExitCode!=0)throw new Exception("Worker still alive or unexpected exit: "+(worker.HasExited?worker.ExitCode.ToString():"active"));
                        Thread.Sleep(300);first.Refresh();
                        Console.WriteLine("CLOSED {0} working={1:F2} MiB, private={2:F2} MiB, handles={3}",loop,first.WorkingSet64/1048576d,first.PrivateMemorySize64/1048576d,first.HandleCount);
                    }
                }
                Close(hwnd);
                if (!first.WaitForExit(5000) || first.ExitCode != 0 || hadProfile!=Directory.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DotDeskSlack")))
                    throw new Exception("Unexpected exit or profile write");
                Console.WriteLine("OK - second launch, offline click to native input, cancel, exit, no profile directory change");
                return 0;
            }
            catch (Exception e)
            {
                Console.Error.WriteLine(e.Message);
                if (!first.HasExited)
                {
                    Close(Owned(first,false));
                    Thread.Sleep(250);
                    Close(Owned(first,true));
                }
                return 1;
            }
        }
    }
}
