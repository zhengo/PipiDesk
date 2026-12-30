using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web;

namespace DotDesk.Pilot
{
    // Public client. Only the OS browser handles Slack sign-in. Never accept a
    // token in a text box, a command-line argument, or a configuration file.
    internal sealed class Login
    {
        internal const int Port = 53682;
        internal const string Redirect = "http://localhost:53682/dotdesk/callback";
        internal const string Scopes = "chat:write,im:write,im:history";
        internal readonly string Client;
        internal readonly string Peer;
        internal readonly string Verifier = RandomUrl();
        internal readonly string State = RandomUrl();

        internal readonly bool Coze;
        internal Login(string client){
            if(!Regex.IsMatch(client??"",@"\A[A-Za-z0-9_-]{4,100}\.app\.coze\z"))throw new PilotError("扣子 Client ID 格式不正确。");
            Client=client;Coze=true;
        }
        internal Login(string client, string peer)
        {
            if (!Regex.IsMatch(client ?? "", @"\A[0-9]{1,25}\.[0-9]{1,25}\z"))
                throw new PilotError("请填写 Slack 应用的 Client ID，两段数字用点分隔。");
            if (!Regex.IsMatch(peer ?? "", @"\A[UW][A-Z0-9]{7,23}\z"))
                throw new PilotError("请在小皮的 Slack 资料里复制成员 ID，通常以 U 开头。");
            Client = client;
            Peer = peer;
        }

        static string Encode(byte[] value)
        {
            return Convert.ToBase64String(value).TrimEnd('=').Replace('+','-').Replace('/','_');
        }
        static string RandomUrl()
        {
            var bytes = new byte[32];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(bytes);
            return Encode(bytes);
        }
        internal string Address()
        {
            using (var sha = SHA256.Create())
                return (Coze?"https://lite.trae.cn/api/permission/oauth2/authorize?response_type=code&client_id="+Client:
                    "https://slack.com/oauth/v2/authorize?client_id=" + Client +
                    "&scope=&user_scope=" + Uri.EscapeDataString(Scopes)) +
                    "&redirect_uri=" + Uri.EscapeDataString(Redirect) + "&state=" + State +
                    "&code_challenge_method=S256&code_challenge=" +
                    Encode(sha.ComputeHash(Encoding.ASCII.GetBytes(Verifier)));
        }

        // Never exchange a code unless both the loopback destination and the
        // one-use state match. Do not echo query parameters into the browser.
        internal string Callback(string request)
        {
            var lines = request.Split(new[] {"\r\n"},StringSplitOptions.None);
            var first = lines[0].Split(' ');
            if (first.Length != 3 || first[0] != "GET" ||
                !first[1].StartsWith("/dotdesk/callback?",StringComparison.Ordinal)) return null;
            int hosts = 0;
            foreach (var line in lines)
            {
                if (!line.StartsWith("Host:", StringComparison.OrdinalIgnoreCase)) continue;
                if (!String.Equals(line.Substring(5).Trim(),"localhost:53682",StringComparison.OrdinalIgnoreCase))
                    return null;
                hosts++;
            }
            if (hosts != 1) return null;
            var query = HttpUtility.ParseQueryString(first[1].Substring(first[1].IndexOf('?')+1));
            if (query["state"] != State) return null;
            if (query["error"] != null) return "";
            var codes = query.GetValues("code");
            if (codes == null || codes.Length != 1 || String.IsNullOrWhiteSpace(codes[0]) || codes[0].Length > 2000)
                return null;
            return codes[0];
        }

        internal async Task<string> Authorize(Action<string> launch, CancellationToken cancel)
        {
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancel))
            {
                deadline.CancelAfter(TimeSpan.FromMinutes(4));
                var listener = new TcpListener(IPAddress.Loopback,Port);
                listener.ExclusiveAddressUse = true;
                try { listener.Start(5); }
                catch (SocketException) { throw new PilotError("本机授权端口 53682 正忙，请关闭其他试验版再试。"); }
                try
                {
                    using (deadline.Token.Register(listener.Stop))
                    {
                        launch(Address());
                        while (!deadline.IsCancellationRequested)
                        {
                            using (var peer = await listener.AcceptTcpClientAsync())
                            {
                                var code = await Serve(peer, deadline.Token);
                                if (code == null) continue;
                                if (code == "") throw new PilotError("授权未通过，未发送消息。");
                                return code;
                            }
                        }
                    }
                }
                catch (ObjectDisposedException) { if (!deadline.IsCancellationRequested) throw; }
                catch (SocketException) { if (!deadline.IsCancellationRequested) throw; }
                finally { listener.Stop(); }
                cancel.ThrowIfCancellationRequested();
                throw new PilotError("授权已超时，请重试。");
            }
        }

        async Task<string> Serve(TcpClient client, CancellationToken cancel)
        {
            using (var readLimit = CancellationTokenSource.CreateLinkedTokenSource(cancel))
            {
                readLimit.CancelAfter(2500);
                using (readLimit.Token.Register(client.Close))
                try
                {
                    var stream = client.GetStream();
                    var bytes = new byte[12288];
                    int length = 0;
                    while (length < bytes.Length)
                    {
                        int n = await stream.ReadAsync(bytes,length,bytes.Length-length);
                        if (n == 0) break;
                        length += n;
                        string text = Encoding.ASCII.GetString(bytes,0,length);
                        int end = text.IndexOf("\r\n\r\n",StringComparison.Ordinal);
                        if (end == -1) continue;
                        string code = Callback(text.Substring(0,end));
                        string status = code == null ? "400 Bad Request" : "200 OK";
                        string body = code == null ? "Invalid request." : "可以关闭此页，回到桌面小皮查看授权结果。";
                        var response = Encoding.UTF8.GetBytes("HTTP/1.1 " + status +
                            "\r\nCache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nContent-Security-Policy: default-src 'none'" +
                            "\r\nContent-Type: text/plain; charset=utf-8\r\nConnection: close\r\n\r\n" + body);
                        await stream.WriteAsync(response,0,response.Length);
                        return code;
                    }
                }
                catch (IOException) { }
                catch (ObjectDisposedException) { }
                catch (SocketException) { }
            }
            return null;
        }
    }
}
