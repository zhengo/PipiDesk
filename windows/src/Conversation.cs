using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Point = System.Drawing.Point;

namespace DotDesk
{
    internal static class Conversation
    {
        const string Origin = "https://chatgpt.com/";
        const string Hex = "[0-9a-fA-F]";
        static readonly Regex Route = new Regex(
            @"\A(?:dots/" + Hex + "{64}~" + Hex + "{32}|c/" + Hex + "{8}-" + Hex +
            "{4}-" + Hex + "{4}-" + Hex + "{4}-" + Hex + @"{12})/?\z",
            RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(150));

        internal static bool Accepts(string input)
        {
            // Validate literal input before URI parsing can collapse dot segments or backslashes.
            if (String.IsNullOrEmpty(input) || input.Length > 128) return false;
            foreach (char c in input) if (c < 33 || c > 126) return false;
            if (!input.StartsWith(Origin, StringComparison.OrdinalIgnoreCase) ||
                !Route.IsMatch(input.Substring(Origin.Length))) return false;
            Uri uri;
            return Uri.TryCreate(input, UriKind.Absolute, out uri) &&
                uri.Scheme == Uri.UriSchemeHttps && uri.Host == "chatgpt.com" && uri.IsDefaultPort &&
                uri.UserInfo.Length == 0 && uri.Query.Length == 0 && uri.Fragment.Length == 0;
        }

        internal static bool Open(string target, Action<ProcessStartInfo> dispatch)
        {
            if (!Accepts(target)) return false;
            try
            {
                dispatch(new ProcessStartInfo(target) { UseShellExecute = true, Verb = "open", ErrorDialog = false });
                return true;
            }
            catch (Win32Exception) { return false; }
            catch (InvalidOperationException) { return false; }
            catch (System.Security.SecurityException) { return false; }
            catch (NotSupportedException) { return false; }
        }
    }

    internal sealed class UserFiles
    {
        readonly string directory;
        readonly string targetFile;
        readonly string positionFile;
        internal bool Unreadable { get; private set; }
        internal string Link { get; private set; }

        internal UserFiles(string folder)
        {
            if (!Path.IsPathRooted(folder)) throw new ArgumentException("Local profile unavailable.");
            directory = folder;
            targetFile = Path.Combine(folder, "conversation.dpapi");
            positionFile = Path.Combine(folder, "position.bin");
            if (!File.Exists(targetFile)) return;
            Unreadable = true;
            TryStorage(delegate {
                long length = new FileInfo(targetFile).Length;
                if (length == 0 || length > 8192) return;
                byte[] bytes = ProtectedData.Unprotect(File.ReadAllBytes(targetFile), null,
                    DataProtectionScope.CurrentUser);
                try
                {
                    string value = Encoding.UTF8.GetString(bytes);
                    if (Conversation.Accepts(value))
                    {
                        Link = value;
                        Unreadable = false;
                    }
                }
                finally { Array.Clear(bytes, 0, bytes.Length); }
            });
        }

        static bool TryStorage(Action action)
        {
            try { action(); return true; }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            catch (CryptographicException) { return false; }
            catch (System.Security.SecurityException) { return false; }
        }

        void WriteAtomic(string path, byte[] data)
        {
            Directory.CreateDirectory(directory);
            var temporary = Path.Combine(directory, Path.GetRandomFileName());
            var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            try
            {
                using (stream) stream.Write(data, 0, data.Length);
                if (File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
            }
            finally { TryStorage(delegate { File.Delete(temporary); }); }
        }

        internal bool Save(string value)
        {
            if (!Conversation.Accepts(value)) return false;
            return TryStorage(delegate {
                byte[] bytes = Encoding.UTF8.GetBytes(value);
                try { WriteAtomic(targetFile, ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser)); }
                finally { Array.Clear(bytes, 0, bytes.Length); }
                Link = value;
                Unreadable = false;
            });
        }

        internal bool Forget()
        {
            return TryStorage(delegate {
                if (Directory.Exists(directory)) File.Delete(targetFile);
                Link = null;
                Unreadable = false;
            });
        }

        internal bool SavePosition(Point value)
        {
            return TryStorage(delegate {
                byte[] bytes = new byte[8];
                BitConverter.GetBytes(value.X).CopyTo(bytes, 0);
                BitConverter.GetBytes(value.Y).CopyTo(bytes, 4);
                WriteAtomic(positionFile, bytes);
            });
        }

        internal Point? Position()
        {
            Point? saved = null;
            TryStorage(delegate {
                if (!File.Exists(positionFile) || new FileInfo(positionFile).Length != 8) return;
                byte[] bytes = File.ReadAllBytes(positionFile);
                if (bytes.Length == 8) saved = new Point(BitConverter.ToInt32(bytes,0), BitConverter.ToInt32(bytes,4));
            });
            return saved;
        }
    }
}
