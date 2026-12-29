using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

namespace DotDesk
{
    internal sealed class Settings
    {
        readonly UserFiles files;
        readonly TextBox entry;
        readonly TextBlock feedback;
        readonly Button clear;
        readonly string explanation;
        readonly Brush normal;
        readonly Window window;
        bool confirming;
        internal Window Dialog { get { return window; } }

        internal Settings(UserFiles user)
        {
            files = user;
            using (var xaml = typeof(Settings).Assembly.GetManifestResourceStream("Settings.xaml"))
                window = (Window)XamlReader.Load(xaml);
            window.Icon = Character.Render(48);
            ((ContentControl)window.FindName("Avatar")).Content = new Character();
            entry = (TextBox)window.FindName("Entry");
            feedback = (TextBlock)window.FindName("Feedback");
            var example = (TextBlock)window.FindName("Example");
            var status = (TextBlock)window.FindName("Status");
            clear = (Button)window.FindName("Clear");
            explanation = feedback.Text;
            normal = feedback.Foreground;

            if (user.Link != null || user.Unreadable)
            {
                clear.Visibility = Visibility.Visible;
                status.Text = user.Unreadable ? "读取失败，请重新设置或清除链接。" : "已设置链接。粘贴新网址可替换原有链接。";
            }
            entry.TextChanged += delegate {
                example.Visibility = entry.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                Reset();
            };
            entry.PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.Key == Key.Enter) { e.Handled = true; Save(); }
            };
            ((Button)window.FindName("Save")).Click += delegate { Save(); };
            ((Button)window.FindName("Cancel")).Click += delegate { window.Close(); };
            clear.Click += delegate {
                if (!confirming)
                {
                    confirming = true;
                    clear.Content = "确认清除";
                    Error("再次点击确认，仅清除本机链接。原对话会保留。");
                    return;
                }
                if (files.Forget()) window.DialogResult = true;
                else Error("无法清除，请检查本机用户目录的写入权限。");
            };
            window.ContentRendered += delegate { entry.Focus(); };
            window.Closed += delegate { entry.Clear(); };
        }

        void Reset()
        {
            confirming = false;
            clear.Content = "清除链接";
            feedback.Text = explanation;
            feedback.Foreground = normal;
        }

        void Error(string message)
        {
            feedback.Text = message;
            feedback.Foreground = Brushes.Sienna;
        }

        void Save()
        {
            Reset();
            if (!Conversation.Accepts(entry.Text))
            {
                Error("需完整的 https://chatgpt.com/dots/…~… 或 /c/… 对话网址。请检查空格、换行和附加参数。");
                entry.Focus();
                return;
            }
            if (files.Save(entry.Text)) window.DialogResult = true;
            else Error("无法在本机加密保存，请检查用户目录的写入权限。");
        }
    }
}
