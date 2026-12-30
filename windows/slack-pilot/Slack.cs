using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Json = System.Collections.Generic.Dictionary<string,object>;

namespace DotDesk.Pilot
{
    internal sealed class PilotError : Exception
    {
        internal readonly int Backoff;
        internal PilotError(string reason, int backoff = 0) : base(reason) { Backoff = backoff; }
    }

    internal sealed class Incoming
    {
        internal string Text;
        internal bool Thread;
        internal decimal Stamp;
    }

    internal sealed class Slack : IDisposable
    {
        readonly HttpClient api;
        string token, dm, self;
        Grant grant;
        Profile storage;
        internal bool AppMarked { get; private set; }
        internal bool StorageError { get; private set; }
        internal Func<DateTime> Now = ()=>DateTime.UtcNow;
        internal string Peer { get; private set; }
        internal string Workspace { get; private set; }
        internal bool Ready { get { return dm != null; } }

        internal Slack() : this(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false }) {}
        internal Slack(HttpMessageHandler handler)
        {
            api = new HttpClient(handler) { BaseAddress = new Uri("https://slack.com/api/"),
                Timeout = TimeSpan.FromSeconds(18), MaxResponseContentBufferSize = 1024*1024 };
        }

        internal static string Value(Json obj, string key)
        {
            object value;
            return obj != null && obj.TryGetValue(key,out value) ? value as string : null;
        }
        static Json ObjectAt(Json obj, string key)
        {
            object value;
            return obj != null && obj.TryGetValue(key,out value) ? value as Json : null;
        }
        static bool Flag(Json obj, string key)
        {
            object value;
            return obj != null && obj.TryGetValue(key,out value) && value is bool && (bool)value;
        }

        static PilotError Failure(string key)
        {
            switch (key)
            {
                case "ratelimited": case "rate_limited": return new PilotError("Slack 限流，请稍后再试。",60);
                case "invalid_refresh_token": case "refresh_token_revoked": case "invalid_grant": case "invalid_auth": case "token_expired": case "token_revoked": case "account_inactive":
                    return new PilotError("Slack 授权已失效，请在设置中清除授权后重新连接。");
                case "missing_scope": case "invalid_scope":
                    return new PilotError("Slack 用户权限不足，请检查应用清单并重新授权。");
                case "channel_not_found": case "user_not_found": case "not_in_channel": case "cannot_dm_bot":
                case "cannot_dm_user": case "im_not_found": case "user_not_visible":
                    return new PilotError("未找到可用私信。请先在同一工作区与小皮手动互发消息。");
                case "invalid_code": case "bad_redirect_uri": case "bad_client_secret": case "bad_code_verifier":
                    return new PilotError("授权交换失败，请检查 Client ID、回调地址和 PKCE。");
                case "restricted_action": case "ekm_access_denied": case "no_permission": case "access_denied":
                    return new PilotError("工作区或 Slack 限制了这项操作，请咨询管理员。");
                default: return new PilotError("Slack 未确认请求，请检查授权和私信是否可用。");
            }
        }

        async Task<Json> Call(string method, CancellationToken ct, params string[] fields)
        {
            var data = new List<KeyValuePair<string,string>>();
            for (int i=0; i<fields.Length; i+=2)
                data.Add(new KeyValuePair<string,string>(fields[i],fields[i+1]));
            bool read = method == "conversations.history" || method == "conversations.replies";
            using (var form = new FormUrlEncodedContent(data))
            using (var request = new HttpRequestMessage(read ? HttpMethod.Get : HttpMethod.Post,
                read ? method + "?" + await form.ReadAsStringAsync() : method))
            {
                if (!read) request.Content = form;
                if (method != "oauth.v2.access")
                {
                    if (String.IsNullOrEmpty(token)) throw new PilotError("尚未授权。");
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer",token);
                }
                using (var response = await api.SendAsync(request,ct))
                {
                    ct.ThrowIfCancellationRequested();
                    if ((int)response.StatusCode == 429)
                    {
                        var delay = response.Headers.RetryAfter;
                        int seconds = delay != null && delay.Delta.HasValue ?
                            (int)Math.Ceiling(delay.Delta.Value.TotalSeconds) : 60;
                        throw new PilotError("Slack 限流，请稍后再试。",Math.Max(1,seconds));
                    }
                    if (!response.IsSuccessStatusCode) throw new PilotError("Slack 连接失败，请先核对私信状态。");
                    var obj = new JavaScriptSerializer().DeserializeObject(await response.Content.ReadAsStringAsync()) as Json;
                    if (!Flag(obj,"ok")) throw Failure(Value(obj,"error"));
                    return obj;
                }
            }
        }

        static bool MatchScope(string scope)
        {
            return new HashSet<string>((scope??"").Split(',')).SetEquals(Login.Scopes.Split(','));
        }

        void Tokens(Json response,bool renewed)
        {
            var user=ObjectAt(response,"authed_user");
            if(user==null || String.IsNullOrEmpty(Value(user,"access_token"))) user=response;
            var scope=Value(user,"scope");
            var access=Value(user,"access_token");
            var refresh=Value(user,"refresh_token");
            var owner=Value(user,"id")??Value(user,"user_id");
            if(Value(user,"token_type")!="user" || String.IsNullOrEmpty(access) ||
                ((!renewed || scope!=null) && !MatchScope(scope)) || (owner!=null && owner!=grant.Self))
                throw new PilotError("授权的用户或权限不匹配，请检查应用清单。");
            object raw;
            int seconds=0;
            if(user.TryGetValue("expires_in",out raw) &&
                (!Int32.TryParse(Convert.ToString(raw,CultureInfo.InvariantCulture),out seconds) ||
                 seconds<=0 || String.IsNullOrEmpty(refresh)))
                throw new PilotError("Slack 未返回完整的续期信息，请检查令牌轮换设置。");
            if(renewed && seconds==0)
                throw new PilotError("未收到新的有效期，请在设置中清除授权后重新连接。");
            token=grant.Access=access;
            grant.Refresh=refresh;
            grant.Expires=seconds==0?0:Now().AddSeconds(seconds).Ticks;
        }

        // All calls are serialized by the UI. Refresh before an operation, never replay a post.
        async Task Renew(CancellationToken ct)
        {
            if(grant==null || grant.Expires==0 || Now().AddMinutes(3).Ticks<grant.Expires) return;
            if(String.IsNullOrEmpty(grant.Refresh)) throw Failure("invalid_auth");
            var response=await Call("oauth.v2.access",ct,"grant_type","refresh_token",
                "client_id",grant.Client,"refresh_token",grant.Refresh);
            ct.ThrowIfCancellationRequested();
            Tokens(response,true);
            Persist();
        }
        void Persist()
        {
            if(storage==null) return;
            try { storage.Save(grant); StorageError=false; }
            catch { StorageError=true; storage.Forget(); }
        }

        internal async Task Bind(Login login,string code,CancellationToken ct,Profile remember=null)
        {
            if (token!=null || Ready) throw new PilotError("请先断开当前连接。");
            var response=await Call("oauth.v2.access",ct,"client_id",login.Client,"code",code,
                "code_verifier",login.Verifier,"redirect_uri",Login.Redirect);
            ct.ThrowIfCancellationRequested();
            var user=ObjectAt(response,"authed_user");
            var team=ObjectAt(response,"team");
            self=Value(user,"id");
            if (String.IsNullOrEmpty(self) || self==login.Peer) throw new PilotError("请填小皮的成员 ID，请勿填自己。");
            grant=new Grant { Client=login.Client,Peer=login.Peer,Self=self,Team=Value(team,"id") };
            if(String.IsNullOrEmpty(grant.Team)) throw new PilotError("无法核对工作区。");
            Tokens(response,false);
            Workspace=Value(team,"name")??"Slack";
            await VerifyRoom(ct);
            ct.ThrowIfCancellationRequested();
            storage=remember;
            Persist();
        }

        internal async Task Restore(Profile profile,Grant saved,CancellationToken ct)
        {
            if(token!=null || Ready) throw new PilotError("请先断开当前连接。");
            var login=new Login(saved.Client,saved.Peer);
            if(String.IsNullOrEmpty(saved.Team)||String.IsNullOrEmpty(saved.Self)||String.IsNullOrEmpty(saved.Room)||
               String.IsNullOrEmpty(saved.Access)||login.Peer==saved.Self) throw Failure("invalid_auth");
            grant=saved; storage=profile;
            token=saved.Access; self=saved.Self;
            await Renew(ct);
            var identity=await Call("auth.test",ct);
            if(Value(identity,"user_id")!=self || Value(identity,"team_id")!=grant.Team)
                throw new PilotError("工作区或账号已变化。请在设置中清除授权后重新连接。");
            Workspace=Value(identity,"team")??"Slack";
            await VerifyRoom(ct);
        }

        async Task VerifyRoom(CancellationToken ct)
        {
            var open=await Call("conversations.open",ct,"users",grant.Peer,"return_im","true","prevent_creation","true");
            var channel=ObjectAt(open,"channel");
            string id=Value(channel,"id");
            if(!Flag(channel,"is_im") || Flag(channel,"is_mpim") || Value(channel,"user")!=grant.Peer ||
                !Regex.IsMatch(id??"",@"\AD[A-Z0-9]{7,23}\z") || (grant.Room!=null && id!=grant.Room))
                throw new PilotError("无法核对现有一对一私信。请检查工作区和小皮的成员 ID。");
            Peer=grant.Peer;
            grant.Room=dm=id;
        }

        static decimal Stamp(string value)
        {
            decimal ts;
            if (value == null || !Regex.IsMatch(value,@"\A[0-9]{1,13}\.[0-9]{1,9}\z") ||
                !Decimal.TryParse(value,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out ts)) return 0;
            return ts;
        }

        internal async Task<string> Send(string text, CancellationToken ct, bool mention=false)
        {
            if (!Ready || String.IsNullOrWhiteSpace(text) || text.Length > 2000)
                throw new PilotError("请先连接，并输入 1 到 2000 个字符。");
            // One POST per explicit button press. Never retry a send automatically.
            await Renew(ct);
            if(mention)
                text="<@"+Peer+"> "+text.Replace("&","&amp;").Replace("<","&lt;").Replace(">","&gt;");
            var posted = await Call("chat.postMessage",ct,"channel",dm,"text",text,
                "unfurl_links","false","unfurl_media","false","mrkdwn",mention?"true":"false","parse","none");
            string ts = Value(posted,"ts");
            var message = ObjectAt(posted,"message");
            if (Value(posted,"channel") != dm || Stamp(ts) <= 0 || Value(message,"user") != self)
                throw new PilotError("无法核对发件人或回执，请先检查 Slack，勿重复发送。");
            AppMarked=!String.IsNullOrEmpty(Value(message,"bot_id")) || ObjectAt(message,"bot_profile")!=null;
            return ts;
        }

        internal async Task<List<Incoming>> Receive(string sent, bool thread, CancellationToken ct)
        {
            if (!Ready || Stamp(sent) <= 0) throw new PilotError("没有有效的发送回执。");
            await Renew(ct);
            var result = thread ?
                await Call("conversations.replies",ct,"channel",dm,"ts",sent,"oldest",sent,"inclusive","false","limit","15") :
                await Call("conversations.history",ct,"channel",dm,"oldest",sent,"inclusive","false","limit","15");
            var items = result.ContainsKey("messages") ? result["messages"] as object[] : null;
            var found = new List<Incoming>();
            if (items == null) return found;
            foreach (var item in items)
            {
                var msg = item as Json;
                if (msg == null || Value(msg,"user") != Peer || Flag(msg,"hidden") ||
                    (msg.ContainsKey("channel") && Value(msg,"channel") != dm)) continue;
                string kind = Value(msg,"subtype");
                if (kind != null && kind != "bot_message" && kind != "thread_broadcast") continue;
                string parent = Value(msg,"thread_ts");
                if (thread ? parent != sent : parent != null && parent != Value(msg,"ts")) continue;
                string body = Value(msg,"text");
                decimal at = Stamp(Value(msg,"ts"));
                if (at <= Stamp(sent) || String.IsNullOrWhiteSpace(body)) continue;
                body = body.Replace("&lt;","<").Replace("&gt;",">").Replace("&amp;","&");
                found.Add(new Incoming { Stamp=at, Thread=thread, Text=body });
            }
            found.Sort((a,b) => a.Stamp.CompareTo(b.Stamp));
            return found;
        }

        public void Dispose()
        {
            grant=null; storage=null; token = null; dm = null; self = null; Peer = null; Workspace = null;
            api.Dispose();
        }
    }
}
