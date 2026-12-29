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
                if (title.ToString() != "桌面小皮 · DotDesk" || overlay != pet) return true;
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
        throw new InvalidOperationException(pet ? "Startup failed" : "Setup dialog missing");
    }

    static void Close(IntPtr hwnd)
    {
        if (hwnd != IntPtr.Zero) PostMessage(hwnd, 0x10, IntPtr.Zero, IntPtr.Zero);
    }

    static int Main(string[] args)
    {
        string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DotDesk");
        if (Directory.Exists(folder) || Process.GetProcessesByName("DotDesk").Length != 0)
        {
            Console.Error.WriteLine("Use a clean test profile with no existing DotDesk process or data.");
            return 2;
        }
        var exe = new ProcessStartInfo(Path.GetFullPath(args[0])) { UseShellExecute = false };
        using (Process first = Process.Start(exe))
        {
            try
            {
                IntPtr hwnd = WaitFor(first,true);
                Thread.Sleep(480);
                Rect r;
                if (!GetWindowRect(hwnd, out r) || GetForegroundWindow() == hwnd)
                    throw new Exception("Passive startup failed");
                Point mid = new Point { X = (r.L+r.R)/2, Y = (r.T+r.B)/2 };
                if (WindowFromPoint(mid) != hwnd ||
                    WindowFromPoint(new Point { X = r.L+1, Y = r.T+1 }) == hwnd)
                    throw new Exception("Unexpected alpha hit testing or overlapping window");
                Console.WriteLine("OK - unpacked executable, passive startup, opaque center, transparent corners");
                using (Process second = Process.Start(exe))
                    if (!second.WaitForExit(5000) || second.ExitCode != 0 || first.HasExited)
                        throw new Exception("Single instance failed");
                if (Directory.Exists(folder)) throw new Exception("Not a clean profile");
                IntPtr center = new IntPtr(((mid.Y-r.T)<<16) | (mid.X-r.L));
                PostMessage(hwnd,0x0201,new IntPtr(1),center);
                PostMessage(hwnd,0x0202,IntPtr.Zero,center);
                IntPtr dialog = WaitFor(first,false);
                Close(dialog);
                Thread.Sleep(300);
                if (Owned(first,false) != IntPtr.Zero) throw new Exception("Cancel failed");
                Close(hwnd);
                if (!first.WaitForExit(5000) || first.ExitCode != 0 || Directory.Exists(folder))
                    throw new Exception("Unexpected exit or profile write");
                Console.WriteLine("OK - second launch, unconfigured click to settings, cancel, exit, no profile writes");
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
