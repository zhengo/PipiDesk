using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Versioning;
using System.Threading;
using System.Windows;

[assembly: AssemblyTitle("DotDesk")]
[assembly: AssemblyProduct("DotDesk")]
[assembly: AssemblyVersion("0.1.0.0")]
[assembly: AssemblyInformationalVersion("0.1.0-preview.1")]
[assembly: TargetFramework(".NETFramework,Version=v4.8")]
[assembly: InternalsVisibleTo("DotDesk.Tests")]

namespace DotDesk
{
    internal static class Program
    {
        [STAThread]
        static void Main()
        {
            // Reopening the executable restores the pet, never opens a conversation.
            bool first;
            using (var restore = new EventWaitHandle(false, EventResetMode.AutoReset,
                @"Local\DotDesk.Restore.7A61BD2E", out first))
            {
                if (!first) { restore.Set(); return; }
                var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
                var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                var pet = new Pet(new UserFiles(Path.Combine(local, "DotDesk")), ShellOpen);
                app.MainWindow = pet;
                var signal = ThreadPool.RegisterWaitForSingleObject(restore, delegate {
                    if (!app.Dispatcher.HasShutdownStarted) app.Dispatcher.BeginInvoke(new Action(pet.Restore));
                }, null, Timeout.Infinite, false);
                try { app.Run(pet); }
                finally { signal.Unregister(null); }
            }
        }

        static void ShellOpen(ProcessStartInfo request)
        {
            var process = Process.Start(request);
            if (process != null) process.Dispose();
        }
    }
}
