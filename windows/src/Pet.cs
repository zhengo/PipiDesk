using System;
using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using Point = System.Drawing.Point;

namespace DotDesk
{
    internal sealed class Pet : Overlay
    {
        readonly UserFiles files;
        readonly Action<ProcessStartInfo> dispatch;
        readonly Gesture drag = new Gesture();
        readonly Character face = new Character();
        readonly Hint hint = new Hint();
        readonly DispatcherTimer blink = new DispatcherTimer();
        readonly Stopwatch sinceOpen = new Stopwatch();
        readonly Forms.NotifyIcon tray;
        readonly Forms.ContextMenuStrip menu;
        readonly System.Drawing.Icon icon;
        bool hovering;
        bool closing;
        bool correcting;
        Settings editor;

        internal Hint Bubble { get { return hint; } }
        internal Forms.ContextMenuStrip Menu { get { return menu; } }
        internal Window Editor { get { return editor == null ? null : editor.Dialog; } }

        internal Pet(UserFiles config, Action<ProcessStartInfo> opener) : base(false)
        {
            Title = "桌面小皮 · DotDesk";
            files = config;
            dispatch = opener;
            Width = 150;
            Height = 138;
            Content = face;
            Cursor = Cursors.Hand;
            Opacity = 0;
            Loaded += delegate {
                Desktop.Place(Handle, files.Position(), null);
                Opacity = 1;
                face.Greet();
                hint.Tell(Handle, Prompt(), 4200);
                blink.Start();
            };
            blink.Interval = TimeSpan.FromSeconds(4.3);
            blink.Tick += delegate { if (IsVisible && !drag.Pressed) face.Blink(); };

            menu = new Forms.ContextMenuStrip { ShowImageMargin = false };
            menu.Items.Add("打开原对话", null, delegate { Open(); });
            menu.Items.Add("设置链接…", null, delegate { Configure(); });
            menu.Items.Add(new Forms.ToolStripSeparator());
            var visibility = menu.Items.Add("隐藏小皮", null, delegate {
                if (IsVisible) Conceal(); else Restore();
            });
            menu.Items.Add("移回主屏", null, delegate {
                Restore();
                Desktop.Place(Handle, null, null);
                Remember();
            });
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("退出", null, delegate { Close(); });
            menu.Opening += delegate(object sender, System.ComponentModel.CancelEventArgs e) {
                if (Editor != null)
                {
                    e.Cancel = true;
                    Editor.Activate();
                    return;
                }
                hint.Dismiss();
                visibility.Text = IsVisible ? "隐藏小皮" : "显示小皮";
            };
            icon = System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
            tray = new Forms.NotifyIcon { Icon = icon, Text = "桌面小皮 · 单击显示，右键打开菜单",
                ContextMenuStrip = menu, Visible = true };
            tray.MouseClick += delegate(object sender, Forms.MouseEventArgs args) {
                if (args.Button == Forms.MouseButtons.Left) Restore();
            };
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            HwndSource.FromHwnd(Handle).AddHook(HandleMessage);
        }

        protected override void OnClosed(EventArgs e)
        {
            closing = true;
            blink.Stop();
            tray.Visible = false;
            tray.Dispose();
            icon.Dispose();
            menu.Dispose();
            hint.Dismiss();
            hint.Close();
            base.OnClosed(e);
        }

        string Prompt()
        {
            if (files.Unreadable) return "链接不可用，点击重新设置";
            return files.Link == null ? "点击设置原对话" : "点击打开原对话";
        }

        void Remember()
        {
            if (!files.SavePosition(Desktop.Rect(Handle).Location))
                hint.Tell(Handle, "未能记住位置", 3000);
        }

        void Conceal()
        {
            hovering = false;
            hint.Dismiss();
            blink.Stop();
            Hide();
        }

        internal void Restore()
        {
            if (closing) return;
            if (Editor != null) { Editor.Activate(); return; }
            if (!IsVisible) Show();
            Desktop.Place(Handle, Desktop.Rect(Handle).Location, null);
            blink.Start();
            face.Greet();
            hint.Tell(Handle, Prompt(), 2700);
        }

        void Configure()
        {
            if (Editor != null) { Editor.Activate(); return; }
            // A pet parked in the middle of the screen must not cover the editor.
            Conceal();
            editor = new Settings(files);
            bool changed;
            try { changed = editor.Dialog.ShowDialog() == true; }
            finally { editor = null; }
            if (closing) return;
            if (!IsVisible) Restore();
            string message = changed ? (files.Link == null ? "已清除本机链接" : "链接已保存，点击打开") : Prompt();
            hint.Tell(Handle, message, 2800);
        }

        void Open()
        {
            if (closing || Editor != null) return;
            if (files.Link == null) { Configure(); return; }
            if (sinceOpen.IsRunning && sinceOpen.ElapsedMilliseconds < Forms.SystemInformation.DoubleClickTime) return;
            sinceOpen.Restart();
            bool sent = Conversation.Open(files.Link, dispatch);
            if (!IsVisible) Restore();
            hint.Tell(Handle, sent ? "已请求浏览器打开" : "打开失败，请检查默认浏览器", 3000);
        }

        void Reposition()
        {
            if (correcting || closing || !IsLoaded) return;
            correcting = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate {
                correcting = false;
                if (closing || !IsVisible || drag.Pressed) return;
                Desktop.Place(Handle, Desktop.Rect(Handle).Location, null);
                if (hint.IsVisible) hint.Tell(Handle, Prompt(), 2400);
            }));
        }

        void Hover(Point pointer)
        {
            if (menu.Visible || Editor != null) return;
            if (!hovering)
            {
                Desktop.WatchLeave(Handle);
                hovering = true;
                face.Greet();
                hint.Tell(Handle, Prompt(), 0);
            }
            var r = Desktop.Rect(Handle);
            face.Look((pointer.X - r.X) * 2.0 / r.Width - 1, (pointer.Y - r.Y) * 2.0 / r.Height - 1);
        }

        // Mouse messages are in client pixels. Stay in device space throughout a captured drag.
        IntPtr HandleMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (closing) return IntPtr.Zero;
            switch (msg)
            {
                case 0x0021: // WM_MOUSEACTIVATE
                    handled = true;
                    return new IntPtr(3); // MA_NOACTIVATE
                case 0x007E: case 0x001A: case 0x02E0: // display, work area, DPI
                    Reposition();
                    return IntPtr.Zero;
                case 0x0215: // WM_CAPTURECHANGED
                    drag.Cancel();
                    Cursor = Cursors.Hand;
                    return IntPtr.Zero;
                case 0x02A3: // WM_MOUSELEAVE
                    hovering = false;
                    face.Look(0,0);
                    if (!drag.Pressed) hint.Dismiss();
                    return IntPtr.Zero;
                case 0x0200: case 0x0201: case 0x0202: case 0x0203: case 0x0205:
                    break;
                default: return IntPtr.Zero;
            }
            if (!IsVisible || Editor != null) return IntPtr.Zero;
            var point = new Point((short)(long)lParam, (short)((long)lParam >> 16));
            Desktop.ClientToScreen(hwnd, ref point);
            if (msg == 0x0205) // right button up
            {
                if (!drag.Pressed) menu.Show(point);
                handled = true;
            }
            else if (msg == 0x0201 || msg == 0x0203) // left down or double-click down
            {
                hint.Dismiss();
                drag.Start(point, Desktop.Rect(hwnd).Location, Desktop.GetDpiForWindow(hwnd));
                Desktop.SetCapture(hwnd);
                handled = true;
            }
            else if (drag.Pressed)
            {
                var desired = drag.Move(point);
                if (desired.HasValue)
                {
                    Cursor = Cursors.SizeAll;
                    Desktop.Place(hwnd, desired.Value, point);
                }
                if (msg == 0x0202)
                {
                    bool moved = drag.Moved;
                    drag.Cancel();
                    Desktop.ReleaseCapture();
                    Cursor = Cursors.Hand;
                    if (moved) Remember();
                    else Dispatcher.BeginInvoke(new Action(Open));
                }
                handled = true;
            }
            else if (msg == 0x0200) Hover(point);
            return IntPtr.Zero;
        }
    }
}
