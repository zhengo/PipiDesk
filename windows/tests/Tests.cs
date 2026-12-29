using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Pixel = System.Drawing.Point;
using Area = System.Drawing.Rectangle;
using Extent = System.Drawing.Size;

[assembly: TargetFramework(".NETFramework,Version=v4.8")]

namespace DotDesk
{
    internal static class Tests
    {
        static int checks;
        static string dot;
        static string regular;
        static string output;
        static string scratch;
        static Application app;
        static Exception failure;

        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr wp, IntPtr lp);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int index);

        [STAThread]
        static int Main(string[] args)
        {
            try
            {
                output = args[1];
                scratch = Path.Combine(output, "test-" + Guid.NewGuid().ToString("N"));
                Validate(args[0]);
                Storage();
                Geometry();
                app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                app.DispatcherUnhandledException += delegate(object sender, DispatcherUnhandledExceptionEventArgs e) {
                    failure = e.Exception; e.Handled = true; app.Shutdown(1);
                };
                app.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(Interaction));
                app.Run();
                if (failure != null) throw failure;
                Console.WriteLine("PASS - " + checks + " checks, zero real shell launches");
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
            finally
            {
                if (scratch != null && Directory.Exists(scratch))
                {
                    // Remove only the known test artifacts in this run's unique folder.
                    foreach (var name in new[] { "conversation.dpapi", "position.bin", "blocked" })
                        File.Delete(Path.Combine(scratch, name));
                    if (Directory.GetFileSystemEntries(scratch).Length == 0) Directory.Delete(scratch);
                }
            }
        }

        static void Check(bool ok, string label)
        {
            if (!ok) throw new InvalidOperationException("FAILED: " + label);
            ++checks;
        }

        static void Validate(string path)
        {
            var rows = File.ReadAllLines(path);
            int total = 0;
            foreach (var row in rows)
            {
                if (row.Length == 0 || row.StartsWith("#")) continue;
                var fields = row.Split('\t');
                Check(fields.Length == 2 && (fields[0]=="allow" || fields[0]=="deny"), "test row " + total);
                bool allowed = fields[0] == "allow";
                int count = 0;
                bool success = Conversation.Open(fields[1], delegate(ProcessStartInfo info) {
                    count++;
                    Check(info.UseShellExecute && info.Verb == "open" && info.FileName == fields[1] &&
                        info.Arguments.Length == 0 && !info.ErrorDialog, "shell boundary");
                });
                Check(success == allowed && count == (allowed ? 1 : 0), "route " + total);
                if (allowed && fields[1].Contains("/dots/") && dot == null) dot = fields[1];
                if (allowed && fields[1].Contains("/c/") && regular == null) regular = fields[1];
                total++;
            }
            Check(total >= 40 && regular != null && dot != null, "shared cases");
            foreach (var bad in new[] { null, "", dot+"\n", " "+dot, regular+"\r", regular+"\0", new string('a', 5000) })
                Check(!Conversation.Accepts(bad), "invalid length or whitespace");
            Check(!Conversation.Open(dot, delegate { throw new Win32Exception(); }), "shell rejected");
            Console.WriteLine("OK - " + total + " shared URL vectors, controls and dispatch failure");
        }

        static void Storage()
        {
            var config = new UserFiles(scratch);
            Check(!config.Unreadable && config.Link == null, "no profile");
            Check(config.Save(dot), "DPAPI save");
            var path = Path.Combine(scratch, "conversation.dpapi");
            Check(!Encoding.UTF8.GetString(File.ReadAllBytes(path)).Contains(dot), "no plain URL in file");
            Check(new UserFiles(scratch).Link == dot, "round trip");
            Check(config.Save(regular) && new UserFiles(scratch).Link == regular, "replace");
            Check(!config.Save("invalid") && new UserFiles(scratch).Link == regular, "refuse invalid replace");
            File.WriteAllBytes(path, new byte[]{1,2,3});
            config = new UserFiles(scratch);
            Check(config.Link == null && config.Unreadable, "damaged config rejected");
            File.WriteAllBytes(path, new byte[0]);
            Check(new UserFiles(scratch).Unreadable, "empty file rejected");
            Check(config.Forget() && !File.Exists(path), "forget");
            var blocked = Path.Combine(scratch, "blocked");
            File.WriteAllText(blocked, "test");
            Check(!new UserFiles(blocked).Save(dot), "write error");
            var off = new Pixel(-12000, 50000);
            Check(config.SavePosition(off) && new UserFiles(scratch).Position() == off, "negative position persisted");
            Console.WriteLine("OK - isolated DPAPI, replace, damaged file, write failure, removal and position");
        }

        static void Geometry()
        {
            var screens = new[] {new Area(-1920,-230,1920,1040), new Area(0,0,1920,1030), new Area(40,20,1280,720)};
            foreach (var work in screens)
            foreach (int dpi in new[] {96,120,144,192})
            {
                var size = new Extent(150*dpi/96,138*dpi/96);
                var tip = new Extent(252*dpi/96,39*dpi/96);
                foreach (var p in new[] {new Pixel(-40000,40000),new Pixel(40000,-40000),work.Location,new Pixel(700,400)})
                {
                    var pet = new Area(Desktop.Constrain(p, size, work), size);
                    var bubble = new Area(Desktop.Beside(pet, tip, work), tip);
                    Check(work.Contains(pet) && work.Contains(bubble) && !pet.IntersectsWith(bubble), "clamp/flip");
                }
                var drag = new Gesture();
                var zero = new Pixel();
                drag.Start(zero, zero, (uint)dpi);
                Check(!drag.Move(new Pixel(3,3)).HasValue, "ignore jitter");
                Check(drag.Move(new Pixel(10,0)).HasValue && drag.Move(zero).HasValue, "drag out and back");
                drag.Cancel();
                Check(!drag.Move(zero).HasValue, "capture loss");
            }
            Console.WriteLine("OK - synthetic work areas, 100/125/150/200% DPI, click and drag");
        }

        static void Pump()
        {
            var frame = new DispatcherFrame();
            app.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(delegate { frame.Continue = false; }));
            Dispatcher.PushFrame(frame);
        }

        static void Mouse(Pet pet, int msg, int x, int y)
        {
            SendMessage(pet.Handle, msg, new IntPtr(msg == 0x201 ? 1 : 0), new IntPtr((y << 16) | (x & 65535)));
        }

        static void Click(Pet pet)
        {
            Mouse(pet, 0x201, 60, 60);
            Mouse(pet, 0x202, 61, 61);
        }

        static void Press(Window w, string name)
        {
            ((Button)w.FindName(name)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }

        static void Snapshot(FrameworkElement visual, string name, int scale)
        {
            visual.UpdateLayout();
            var pixels = new RenderTargetBitmap((int)Math.Ceiling(visual.ActualWidth * scale),
                (int)Math.Ceiling(visual.ActualHeight * scale), 96*scale, 96*scale, PixelFormats.Pbgra32);
            pixels.Render(visual);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(pixels));
            using (var file = File.Create(Path.Combine(output, name + ".png"))) png.Save(file);
        }

        // Documentation preview from the two application visuals, never from screen pixels.
        static void Preview(Pet pet)
        {
            var panel = new StackPanel { Width = 200, Height = 182 };
            foreach (Window window in new Window[] { pet.Bubble, pet })
            {
                var size = new Rect(0, 0, window.ActualWidth, window.ActualHeight);
                panel.Children.Add(new Border {
                    Width = size.Width, Height = size.Height,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 3, 0, 0),
                    Background = new VisualBrush(window) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = size }
                });
            }
            panel.Measure(new Size(200,182));
            panel.Arrange(new Rect(0,0,200,182));
            Snapshot(panel, "Preview", 2);
        }

        static void DuringDialog(Pet pet, Action<Window> test)
        {
            app.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(delegate {
                var dialog = pet.Editor;
                try
                {
                    Check(dialog != null && dialog.IsVisible, "settings open");
                    test(dialog);
                }
                finally { if (dialog != null && dialog.IsVisible) dialog.Close(); }
            }));
        }

        static void Interaction()
        {
            var config = new UserFiles(scratch);
            var calls = new List<ProcessStartInfo>();
            var pet = new Pet(config, calls.Add);
            app.MainWindow = pet;
            pet.Show();
            Pump();
            var start = Desktop.Rect(pet.Handle);
            var work = System.Windows.Forms.Screen.FromHandle(pet.Handle).WorkingArea;
            Check(work.Contains(start), "recover from absent monitor");
            Check((GetWindowLong(pet.Handle, -20) & 0x08000080) == 0x08000080 && !pet.ShowActivated, "no focus");
            Check((GetWindowLong(pet.Bubble.Handle, -20) & 0x08000020) == 0x08000020, "passive bubble");
            Check(SendMessage(pet.Handle, 0x21, IntPtr.Zero, IntPtr.Zero).ToInt32() == 3, "mouse activation");
            Check(pet.Bubble.IsVisible && pet.Bubble.Message.Contains("设置"), "first use");
            Console.WriteLine("Window " + start.Size + " at " + Desktop.GetDpiForWindow(pet.Handle) + " DPI");
            Mouse(pet, 0x201, 60, 60);
            Mouse(pet, 0x200, 100, 20);
            Mouse(pet, 0x202, 60, 60);
            Pump();
            var moved = Desktop.Rect(pet.Handle);
            Check(start.Location != moved.Location && config.Position() == moved.Location && pet.Editor == null,
                "real drag without click");
            Click(pet);
            DuringDialog(pet, delegate(Window dialog) {
                Check(!pet.IsVisible && !pet.Bubble.IsVisible, "pet cannot cover settings");
                Snapshot(dialog, "Settings", 2);
                var entry = (TextBox)dialog.FindName("Entry");
                entry.Text = "https://example.invalid";
                Press(dialog,"Save");
                Check(dialog.IsVisible && config.Link == null, "inline rejection");
                entry.Text = dot;
                Press(dialog,"Save");
            });
            Pump();
            Check(config.Link == dot && calls.Count == 0 && pet.Editor == null, "save without navigation");
            Mouse(pet, 0x2a3, 0, 0);
            Mouse(pet, 0x200, 65, 65);
            // With a synthetic move, the hardware cursor is still on the user's own window.
            // Windows posts WM_MOUSELEAVE on the next pump. Inspect the synchronous state.
            Check(pet.Bubble.IsVisible && pet.Bubble.Message.Contains("打开"), "hover");
            Snapshot(pet.Bubble, "Bubble", 2);
            Snapshot(pet, "Pet", 3);
            Preview(pet);
            Mouse(pet, 0x2a3, 0, 0);
            Check(!pet.Bubble.IsVisible, "leave");
            Click(pet);
            Click(pet);
            Pump();
            Check(calls.Count == 1 && calls[0].FileName == dot && calls[0].UseShellExecute,
                "single dispatch on double click");
            Mouse(pet, 0x205, 60, 60);
            Pump();
            Check(pet.Menu.Visible, "right click");
            pet.Menu.Close();
            pet.Menu.Items[3].PerformClick();
            Check(!pet.IsVisible && !pet.Bubble.IsVisible, "hide");
            pet.Restore();
            Check(pet.IsVisible, "tray restore");
            pet.Close();
            Pump();
            config = new UserFiles(scratch);
            pet = new Pet(config, calls.Add);
            app.MainWindow = pet;
            pet.Show();
            Pump();
            Check(Desktop.Rect(pet.Handle).Location == moved.Location, "restored position");
            pet.Menu.Items[0].PerformClick();
            Check(calls.Count == 2 && calls[1].FileName == dot, "menu opens saved URL");
            DuringDialog(pet, delegate(Window dialog) {
                Check(((TextBox)dialog.FindName("Entry")).Text.Length == 0, "no URL echo");
                Press(dialog, "Clear");
                Check(config.Link == dot, "confirm before removal");
                Press(dialog, "Clear");
            });
            pet.Menu.Items[1].PerformClick();
            Check(new UserFiles(scratch).Link == null && calls.Count == 2, "link cleared");
            Click(pet);
            DuringDialog(pet, delegate(Window dialog) { Press(dialog,"Cancel"); });
            Pump();
            Check(pet.Editor == null && calls.Count == 2, "cancel without opening");
            pet.Menu.Items[6].PerformClick();
            Check(!pet.IsVisible, "exit");
            Check(config.Save(regular), "set standard chat");
            pet = new Pet(config, delegate { throw new Win32Exception(); });
            app.MainWindow = pet;
            pet.Show();
            Pump();
            Click(pet);
            Pump();
            Check(pet.Bubble.Message.Contains("失败") && config.Link == regular, "failure bubble without fallback");
            pet.Close();
            Console.WriteLine("OK - WPF window, settings, hover, click, drag, right-click menu, hide/restore, restart, exit");
            app.Shutdown();
        }
    }
}
