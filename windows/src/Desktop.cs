using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Controls;
using Area = System.Drawing.Rectangle;
using Point = System.Drawing.Point;
using Size = System.Drawing.Size;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using FontFamily = System.Windows.Media.FontFamily;
using Screen = System.Windows.Forms.Screen;

namespace DotDesk
{
    internal static class Desktop
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Bounds { internal int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        struct Tracking { internal int Size, Flags; internal IntPtr Window; internal int Timeout; }

        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out Bounds raw);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr window, int index);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr window, int index, int flags);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int w, int h, uint flags);
        [DllImport("user32.dll")] static extern bool TrackMouseEvent(ref Tracking state);
        [DllImport("user32.dll")] internal static extern IntPtr SetCapture(IntPtr window);
        [DllImport("user32.dll")] internal static extern bool ReleaseCapture();
        [DllImport("user32.dll")] internal static extern uint GetDpiForWindow(IntPtr window);
        [DllImport("user32.dll")] internal static extern bool ClientToScreen(IntPtr window, ref Point position);

        internal static void Passive(IntPtr window, bool clickThrough)
        {
            // GWL_EXSTYLE, WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW, optionally WS_EX_TRANSPARENT.
            int flags = GetWindowLong(window, -20) | 0x08000080;
            SetWindowLong(window, -20, clickThrough ? flags | 0x20 : flags);
        }

        internal static void WatchLeave(IntPtr window)
        {
            var state = new Tracking { Size = Marshal.SizeOf(typeof(Tracking)), Flags = 2, Window = window };
            TrackMouseEvent(ref state);
        }

        internal static Area Rect(IntPtr window)
        {
            Bounds r;
            GetWindowRect(window, out r);
            return Area.FromLTRB(r.Left,r.Top,r.Right,r.Bottom);
        }

        internal static Point Constrain(Point p, Size size, Area work)
        {
            return new Point(Math.Max(work.Left, Math.Min(p.X, work.Right - size.Width)),
                Math.Max(work.Top, Math.Min(p.Y, work.Bottom - size.Height)));
        }

        internal static Point Beside(Area pet, Size hint, Area work)
        {
            int x = pet.Left + (pet.Width - hint.Width) / 2;
            int y = pet.Top - hint.Height;
            if (y < work.Top) y = pet.Bottom;
            return Constrain(new Point(x, y), hint, work);
        }

        internal static void Move(IntPtr window, Point position)
        {
            // Keep both z-order and keyboard focus unchanged.
            SetWindowPos(window, IntPtr.Zero, position.X, position.Y, 0, 0, 0x15);
        }

        internal static void Place(IntPtr window, Point? desired, Point? cursor)
        {
            Size size = Rect(window).Size;
            var work = cursor.HasValue ? Screen.FromPoint(cursor.Value).WorkingArea :
                desired.HasValue ? Screen.FromPoint(desired.Value).WorkingArea : Screen.PrimaryScreen.WorkingArea;
            var target = desired ?? new Point(work.Right - size.Width - 32, work.Bottom - size.Height - 24);
            Move(window, Constrain(target, size, work));
            // Recheck the physical bounds after a possible WM_DPICHANGED.
            var actual = Rect(window);
            if (!work.Contains(actual))
                Move(window, Constrain(actual.Location, actual.Size, work));
        }
    }

    internal sealed class Gesture
    {
        Point down;
        Point origin;
        int threshold;
        internal bool Pressed { get; private set; }
        internal bool Moved { get; private set; }

        internal void Start(Point p, Point location, uint dpi)
        {
            Pressed = true;
            Moved = false;
            down = p;
            origin = location;
            threshold = Math.Max(5, (int)Math.Round(dpi * 5.0 / 96));
        }

        internal Point? Move(Point p)
        {
            if (!Pressed) return null;
            int dx = p.X - down.X, dy = p.Y - down.Y;
            Moved |= Math.Abs(dx) >= threshold || Math.Abs(dy) >= threshold;
            return Moved ? new Point(origin.X + dx, origin.Y + dy) : (Point?)null;
        }

        internal void Cancel() { Pressed = false; }
    }

    internal class Overlay : Window
    {
        internal IntPtr Handle { get; private set; }
        readonly bool transparent;

        internal Overlay(bool clickThrough)
        {
            transparent = clickThrough;
            Topmost = true;
            ShowActivated = false;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Focusable = false;
            IsHitTestVisible = !clickThrough;
            WindowStartupLocation = WindowStartupLocation.Manual;
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            Handle = new WindowInteropHelper(this).Handle;
            Desktop.Passive(Handle, transparent);
        }
    }

    internal sealed class Hint : Overlay
    {
        readonly TextBlock description = new TextBlock();
        readonly DispatcherTimer timer = new DispatcherTimer();
        internal string Message { get { return description.Text; } }

        static Brush Shade(byte red, byte green, byte blue)
        {
            return new SolidColorBrush(Color.FromRgb(red, green, blue));
        }

        internal Hint() : base(true)
        {
            Title = "DotDesk · 本地提示";
            SizeToContent = SizeToContent.WidthAndHeight;
            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            FontFamily = new FontFamily("Microsoft YaHei UI");
            FontSize = 13;
            var chip = new Border { Background = Shade(255,215,76), CornerRadius = new CornerRadius(9),
                Padding = new Thickness(8,3,8,3), VerticalAlignment = VerticalAlignment.Center };
            chip.Child = new TextBlock { Text = "本地提示", FontSize = 11, Foreground = Shade(61,40,7),
                FontWeight = FontWeights.SemiBold };
            row.Children.Add(chip);
            description.Margin = new Thickness(9,0,4,0);
            description.VerticalAlignment = VerticalAlignment.Center;
            description.Foreground = Brushes.White;
            row.Children.Add(description);
            Content = new Border { Background = Shade(41,39,45), CornerRadius = new CornerRadius(17),
                Padding = new Thickness(7,7,10,7), Child = row,
                BorderThickness = new Thickness(1), BorderBrush = Shade(87,84,84) };
            timer.Tick += delegate { Dismiss(); };
        }

        internal void Dismiss()
        {
            timer.Stop();
            if (IsVisible) Hide();
        }

        internal void Tell(IntPtr pet, string message, int milliseconds)
        {
            timer.Stop();
            description.Text = message;
            var area = Desktop.Rect(pet);
            var work = Screen.FromHandle(pet).WorkingArea;
            Opacity = 0;
            if (!IsVisible) Show();
            UpdateLayout();
            Desktop.Move(Handle, Desktop.Beside(area, Desktop.Rect(Handle).Size, work));
            UpdateLayout();
            Desktop.Move(Handle, Desktop.Beside(area, Desktop.Rect(Handle).Size, work));
            Opacity = 1;
            if (milliseconds > 0)
            {
                timer.Interval = TimeSpan.FromMilliseconds(milliseconds);
                timer.Start();
            }
        }
    }
}
