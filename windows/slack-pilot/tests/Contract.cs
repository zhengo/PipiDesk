using System;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using DotDesk.Pilot;

class MockSlack : HttpMessageHandler {
    public bool unknown,deny,rate,wrongIdentity,rotating,mention;
    public int rotations;
    public int sent, read;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct) {
        string body = req.Content == null ? "" : await req.Content.ReadAsStringAsync();
        var values = HttpUtility.ParseQueryString(body);
        var url=req.RequestUri;
        Program.Check(url.Scheme=="https" && url.Host=="slack.com" && !url.Query.Contains("fake"),"no secret in URL");
        if(!url.AbsolutePath.EndsWith("/oauth.v2.access"))
            Program.Check(req.Headers.Authorization.Parameter==(rotations==0?"fake":"renewed") && req.Headers.Authorization.Scheme=="Bearer","bearer");
        string result;
        switch(url.AbsolutePath) {
            case "/api/auth.test":
                result=@"{""ok"":true,""user_id"":""U11111111"",""team_id"":""T11111111"",""team"":""Local test""}";
                if(wrongIdentity)result=result.Replace("T11111111","T22222222");
                break;
            case "/api/oauth.v2.access":
                if(values["grant_type"]=="refresh_token") {
                    Program.Check(values["client_secret"]==null && values["code_verifier"]==null &&
                        values["refresh_token"]=="rotate"+rotations && req.Headers.Authorization==null,"rotation");
                    rotations++;
                    result="{\"ok\":true,\"token_type\":\"user\",\"access_token\":\"renewed\",\"expires_in\":43200,\"refresh_token\":\"rotate"+rotations+"\"}";
                    break;
                }
                Program.Check(values["client_secret"]==null && values["code_verifier"].Length==43 && req.Headers.Authorization==null,"public client");
                result=@"{""ok"":true,""team"":{""id"":""T11111111"",""name"":""Local test""},""authed_user"":{""id"":""U11111111"",""token_type"":""user"",""access_token"":""fake"",""scope"":""im:write,chat:write,im:history""}}";
                if(rotating) result=result.Replace("\"fake\"","\"fake\",\"refresh_token\":\"rotate0\",\"expires_in\":43200");
                if(deny)result=result.Replace("im:history","extra");
                break;
            case "/api/conversations.open":
                Program.Check(values["prevent_creation"]=="true" && values["users"]=="U22222222","existing DM only");
                result=@"{""ok"":true,""channel"":{""id"":""D00000000"",""is_im"":true,""user"":""U22222222""}}";
                if(unknown) result=result.Replace("U22222222","U33333333");
                break;
            case "/api/chat.postMessage":
                sent++;
                Program.Check(values["channel"]=="D00000000" && values["unfurl_links"]=="false","DM only");
                if(mention) Program.Check(values["mrkdwn"]=="true" && values["text"]=="<@U22222222> &lt;@other&gt; &amp; 你好","only peer mention");
                else Program.Check(values["text"]=="你好 & 测试" && values["mrkdwn"]=="false","plain text");
                result=@"{""ok"":true,""channel"":""D00000000"",""message"":{""user"":""U11111111"",""bot_id"":""B11111111""},""ts"":""100.000001""}";
                break;
            case "/api/conversations.replies":
            case "/api/conversations.history":
                read++;
                var query=HttpUtility.ParseQueryString(url.Query);
                Program.Check(query["oldest"]=="100.000001" && query["channel"]=="D00000000" && query["inclusive"]=="false","no previous messages");
                if(rate) {
                    var r=new HttpResponseMessage((HttpStatusCode)429);
                    r.Headers.RetryAfter=new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(25));return r;
                }
                result=@"{""ok"":true,""messages"":[
                    {""user"":""U11111111"",""ts"":""100.000002"",""text"":""self""},
                    {""user"":""U22222222"",""ts"":""99.000000"",""text"":""old""},
                    {""user"":""U22222222"",""ts"":""100.000003"",""thread_ts"":""100.000001"",""text"":""reply""},
                    {""user"":""U22222222"",""ts"":""100.000004"",""text"":""new""},
                    {""user"":""U22222222"",""ts"":""100.000005"",""thread_ts"":""88.000001"",""text"":""other thread""},
                    {""user"":""U33333333"",""ts"":""100.000006"",""text"":""other person""},
                    {""user"":""U22222222"",""ts"":""100.000007"",""channel"":""D99999999"",""text"":""other DM""}
                ]}";break;
            default:throw new Exception("unexpected network target");
        }
        return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(result,Encoding.UTF8,"application/json")};
    }
}
class Program {
    static int checks;
    public static void Check(bool ok,string note) {if(!ok)throw new Exception(note); checks++;}
    static void Main() {try{Run().GetAwaiter().GetResult();}catch(Exception e){Console.Error.WriteLine("Check "+checks+" failed: "+e.GetType().Name+" "+e.Message);Environment.ExitCode=1;return;} Console.WriteLine("PASS: "+checks+" offline assertions; 0 live requests.");}
    static async Task Run() {
        await AboutMock.Verify();await CloudMock.Verify();await PlansMock.Verify();
        var auth=new Login("12345.67890","U22222222");
        string line="GET /dotdesk/callback?state="+auth.State+"&code=local HTTP/1.1\r\nHost: localhost:53682";
        Check(auth.Callback(line)=="local","valid redirect");
        Check(auth.Callback(line.Replace(auth.State,"bad"))==null,"reject bad state");
        Check(auth.Callback(line.Replace("localhost","test.invalid"))==null,"reject bad host");
        Check(auth.Callback(line.Replace("code=local","code=1&code=2"))==null,"duplicate code");
        Check(!auth.Address().Contains(auth.Verifier) && auth.Address().Contains("code_challenge_method=S256"),"verifier stays local");
        var ct=CancellationToken.None;
        foreach(var mock in new[]{new MockSlack{unknown=true},new MockSlack{deny=true}})using(var bad=new Slack(mock)) {
           try{await bad.Bind(auth,"local",ct);throw new Exception("invalid peer accepted");}
           catch(PilotError){Check(!bad.Ready && mock.sent==0 && mock.read==0,"fail closed");}
        }
        var path="test-"+Guid.NewGuid().ToString("N");
        var store=new Profile(path);
        var frozen=DateTime.UtcNow;
        using(var original=new Slack(new MockSlack{rotating=true})){
            original.Now=()=>frozen;
            await original.Bind(auth,"local",ct,store);
            Check(store.Saved && !original.StorageError,"remember grant");
            var payload=System.IO.File.ReadAllBytes(System.IO.Path.Combine(path,"session.dpapi"));
            Check(!Encoding.UTF8.GetString(payload).Contains("rotate0"),"no plaintext refresh");
        }
        var cycle=new MockSlack();
        using(var restored=new Slack(cycle)){
            restored.Now=()=>frozen.AddHours(13);
            await restored.Restore(store,store.Load(),ct);
            Check(restored.Ready && cycle.rotations==1 && cycle.sent==0 && cycle.read==0 && store.Load().Refresh=="rotate1","resume after expiry");
            restored.Now=()=>frozen.AddHours(26);
            await restored.Send("你好 & 测试",ct);
            Check(cycle.sent==1 && cycle.rotations==2 && store.Load().Refresh=="rotate2","renew before single send");
        }
        using(var bad=new Slack(new MockSlack{wrongIdentity=true,rotations=2})){
            try{await bad.Restore(store,store.Load(),ct);throw new Exception("wrong team accepted");}
            catch(PilotError){Check(!bad.Ready,"team mismatch");}
        }
        Check(store.Forget()&&!store.Saved,"forget");
        System.IO.Directory.Delete(path);
        using(var extra=new Slack(new MockSlack{mention=true})){
            await extra.Bind(auth,"local",ct);
            await extra.Send("<@other> & 你好",ct,true);
            Check(extra.AppMarked,"distinguish app-marked delivery");
        }
        var http=new MockSlack();
        using(var ok=new Slack(http)) {
            await ok.Bind(auth,"local",ct);
            Check(ok.Ready && http.sent==0 && http.read==0,"no automatic send or read");
            var ts=await ok.Send("你好 & 测试",ct);
            var a=await ok.Receive(ts,true,ct);
            var b=await ok.Receive(ts,false,ct);
            Check(a.Count==1 && a[0].Text=="reply" && a[0].Thread,"thread");
            Check(b.Count==1 && b[0].Text=="new" && !b[0].Thread,"new standalone");
            http.rate=true;
            try{await ok.Receive(ts,true,ct); throw new Exception("missing rate handling");}
            catch(PilotError e){Check(e.Backoff==25 && http.sent==1,"backoff, no resend");}
        }
    }
}

class CloudMock : HttpMessageHandler {
    internal int requests;
    internal bool wrong,denied;
    internal static Partner Ali(){return new Partner{Name="设计助手",Provider="bailian",Target="example-application",Access="sk-"+"local-demo-not-valid"};}
    internal static Partner Bot(){return new Partner{Name="日程管家",Provider="coze",Target="12345678",Client="example.app.coze"};}
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct){
        requests++;
        var u=req.RequestUri;
        string body=await req.Content.ReadAsStringAsync();
        Program.Check(u.Scheme=="https" && req.Method==HttpMethod.Post,"cloud HTTPS");
        if(denied)return new HttpResponseMessage(HttpStatusCode.Unauthorized);
        string result="";
        if(u.Host=="dashscope.aliyuncs.com"){
            Program.Check(u.AbsolutePath=="/api/v1/apps/example-application/completion" && req.Headers.Authorization.Parameter==Ali().Access && !body.Contains("client_id") && !body.Contains("Slack"),"Bailian isolated");
            if(body.Contains("next"))Program.Check(body.Contains("\"session_id\":\"local-session\""),"resume Bailian");
            result="{\"output\":{\"finish_reason\":\"stop\",\"text\":\"这是一条百炼模拟回复。\",\"session_id\":\"local-session\"}}";
        }else if(u.Host=="api.coze.cn" && u.AbsolutePath=="/api/permission/oauth2/token"){
            Program.Check(req.Headers.Authorization==null && !body.Contains("client_secret") && (body.Contains("code_verifier") || body.Contains("demo-refresh")),"PKCE or refresh");
            result="{\"access_token\":\"demo-access\",\"refresh_token\":\"demo-refresh\",\"expires_in\":"+(DateTimeOffset.UtcNow.ToUnixTimeSeconds()+900)+"}";
        }else{
            Program.Check(u.Host=="api.coze.cn" && u.AbsolutePath=="/v3/chat" && req.Headers.Authorization.Parameter=="demo-access" && body.Contains("\"stream\":true") && !body.Contains("local-session"),"coze isolated");
            if(body.Contains("next"))Program.Check(u.Query=="?conversation_id=1234000","resume coze");
            result="event: conversation.chat.created\ndata: {\"conversation_id\":\"1234000\",\"bot_id\":\"12345678\",\"id\":\"111\"}\n\n"+
                "event: conversation.message.completed\ndata: {\"type\":\"tool_output\",\"content\":\"not visible\"}\n\n"+
                "event: conversation.message.completed\ndata: {\"type\":\"answer\",\"role\":\"assistant\",\"content_type\":\"text\",\"content\":\"这是一条扣子模拟回复。\",\"chat_id\":\"111\"}\n\n"+
                "event: conversation.chat.completed\ndata: {\"conversation_id\":\"1234000\",\"id\":\"111\"}\n\nevent: done\ndata: \"[DONE]\"\n";
            if(wrong)result=result.Replace("12345678","87654321");
        }
        return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(result,Encoding.UTF8)};
    }
    internal static async Task Verify(){
        var http=new CloudMock();var a=Ali();var b=Bot();var ct=CancellationToken.None;
        var legacy=Ali();legacy.Access="sk-sp-"+"legacy-invalid-example";
        var prior=new PartnerBook();prior.Items.Add(legacy);prior.Items.Add(a);prior.Selected=a.Slot;
        prior.Validate();
        Program.Check(prior.Current==a && legacy.NeedsApiKey && !a.NeedsApiKey,"legacy plan key does not lock other partners");
        bool rejected=false;
        try{legacy.Validate();}catch(PilotError){rejected=true;}
        Program.Check(rejected,"legacy plan key cannot send through paid app");
        using(var api=new PartnerApi(http)){
            int saves=0;Action persist=()=>saves++;
            var login=new Login(b.Client);
            Program.Check(new Uri(login.Address()).Host=="lite.trae.cn" && login.Address().Contains("code_challenge_method=S256") && !login.Address().Contains(login.Verifier),"PKCE browser request");
            await api.Grant(b,login,"example",ct);b.Expiry=1;
            Program.Check((await api.Ask(b,"hello",persist,ct))=="这是一条扣子模拟回复。" && saves==2,"renew + isolate tool messages");
            await api.Ask(b,"next",persist,ct);
            await api.Ask(a,"hello",persist,ct);await api.Ask(a,"next",persist,ct);
            Program.Check(saves==3 && http.requests==6,"no extra grants");
            http.wrong=true;
            try{await api.Ask(b,"hello",persist,ct);throw new Exception("wrong bot");}catch(PilotError){}
            http.denied=true;
            try{await api.Ask(a,"hello",persist,ct);throw new Exception("denied");}catch(PilotError){}
            Program.Check(http.requests==8,"no retry");
            a.Target="../outside";
            try{await api.Ask(a,"hello",persist,ct);throw new Exception("invalid id");}catch(PilotError){}
            Program.Check(http.requests==8,"reject invalid id locally");
        }
    }
}

class PlansMock : HttpMessageHandler {
    internal int Sent;
    internal bool Throttle,Incomplete;
    internal static string Fake(string id){return (id=="m-plan"?"sk-cp-":id=="kimi-code"?"sk-kimi-":"sk-")+"offline-only-sample";}
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct){
        Sent++;
        string body=await req.Content.ReadAsStringAsync();
        var u=req.RequestUri;
        string id=u.Host=="api.kimi.com"?"kimi-code":u.Host=="api.minimax.cn"?"m-plan":u.Host=="api.deepseek.com"?"deepseek":u.Host=="ark.cn-beijing.volces.com"?"doubao":"maas";
        var model=ModelRoute.Find(id);
        Program.Check(req.Method==HttpMethod.Post && u.AbsoluteUri==model.Url && u.Scheme=="https" && u.Query=="","fixed model endpoint");
        Program.Check(req.Headers.UserAgent.ToString().StartsWith("PipiDesk/") && req.Headers.Authorization.Parameter==Fake(id),"client and credential");
        Program.Check(!body.Contains("offline-only") && !body.Contains("discarded") && !body.Contains("never-in-json") && !body.Contains("Slack"),"body excludes unrelated data");
        if(Sent==2 && body.Contains("follow-up"))Program.Check(body.Contains("first-turn") && body.Contains("assistant"),"same route context");
        if(Throttle)return new HttpResponseMessage((HttpStatusCode)429);
        string data="{\"choices\":[{\"message\":{\"role\":\"assistant\",\"reasoning_content\":\"discarded\",\"content\":\"<think>discarded</think>模拟文本回复\"},\"finish_reason\":\""+(Incomplete?"length":"stop")+"\"}]}";
        return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(data,Encoding.UTF8)};
    }
    internal static async Task Verify(){
        var date=new DateTime(2026,12,31);
        var p=new Partner{Provider="kimi-code",Name="演示",Access=Fake("kimi-code"),Target="k3.2-flash",Limit=1};
        try{p.Reserve(date,false,delegate{});throw new Exception("missing confirmation");}catch(PilotError){}
        try{p.Reserve(date,true,delegate{throw new System.IO.IOException();});throw new Exception("disk");}catch(System.IO.IOException){}
        Program.Check(p.Count==0 && p.ConsentVersion==0,"storage failure before billing");
        p.Reserve(date,true,delegate{});
        try{p.Reserve(date,true,delegate{});throw new Exception("missing cap");}catch(PilotError){}
        Program.Check(p.Capped(date) && !p.Capped(date.AddDays(1)),"month boundary");
        p.Reserve(date.AddDays(1),false,delegate{});
        Program.Check(p.Count==1 && p.Month==202701,"consent retained on rollover");
        var ct=CancellationToken.None;
        foreach(var route in ModelRoute.All){
            if(route.Url==null)continue;
            var http=new PlansMock();
            using(var api=new PartnerApi(http)){
                p=new Partner{Name="演示",Provider=route.Id,Target=route.Models[0],Access=Fake(route.Id)};
                string real=p.Access;
                p.Access=Fake(route.Plan?"deepseek":"m-plan");
                try{await api.Ask(p,"x",delegate{},ct);throw new Exception("wrong plan");}catch(PilotError){}
                p.Access=real;
                p.Target="unlisted";
                try{await api.Ask(p,"x",delegate{},ct);throw new Exception("wrong target");}catch(System.IO.InvalidDataException){}
                Program.Check(http.Sent==0,"key and model rejected locally");
                p.Target=route.Models[0];
                var text=await api.Ask(p,"first-turn",delegate{},ct);
                Program.Check(text=="模拟文本回复" && p.Turns.Count==2,"only final answer");
                await api.Ask(p,"follow-up",delegate{},ct);
                await api.Ask(p,"third",delegate{},ct);
                Program.Check(p.Turns.Count==4 && !p.Turns.Contains("first-turn"),"bounded memory");
                http.Incomplete=true;
                try{await api.Ask(p,"partial",delegate{},ct);throw new Exception("incomplete");}catch(PilotError){}
                http.Throttle=true;
                try{await api.Ask(p,"no fallback",delegate{},ct);throw new Exception("throttle");}catch(PilotError){}
                Program.Check(http.Sent==5 && p.Turns.Count==4,"no automatic retry or fallback");
                var profile=new Profile("test-"+Guid.NewGuid().ToString("N"));
                var book=new PartnerBook{Selected=p.Slot};book.Items.Add(p);
                p.Turns.Add("never-in-json");
                profile.SavePartners(book);
                Program.Check(profile.LoadPartners().Current.Turns.Count==0,"dialogue never serialized");
            }
        }
    }
}

class AboutMock : HttpMessageHandler {
    public string Payload="{}";public HttpStatusCode Status=HttpStatusCode.OK;
    public string Address;public bool Delay=false;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct){
        Address=req.RequestUri.AbsoluteUri;
        Program.Check(req.Method==HttpMethod.Get && req.Content==null && req.Headers.Authorization==null && !req.Headers.Contains("Cookie"),"anonymous about request");
        if(Delay)await Task.Delay(2000,ct);
        return new HttpResponseMessage(Status){Content=new StringContent(Payload,Encoding.UTF8,"application/json")};
    }
    public static async Task Verify(){
        var ct=CancellationToken.None;
        Program.Check(typeof(ProductInfo).Assembly.GetName().Version.ToString(3)==ProductInfo.Number.ToString(),"about version");
        var mock=new AboutMock{Payload="{\"product\":\"pipidesk\",\"ready\":true,\"url\":\"https://example.invalid/\"}"};
        Program.Check(await ProductInfo.Check(AboutAction.Site,mock,ct)=="https://duorb.com/pipidesk/" && mock.Address=="https://duorb.com/pipidesk/ready.json","fixed website only");
        foreach(string bad in new[]{"{}","<html>parked</html>","{\"product\":\"other\",\"ready\":true}","{\"product\":\"pipidesk\",\"ready\":\"true\"}","{\"product\":\"pipidesk\",\"ready\":false}"}){
            Program.Check(await ProductInfo.Check(AboutAction.Site,new AboutMock{Payload=bad},ct)==ProductInfo.NotReady,"website must be ready");
        }
        Program.Check(await ProductInfo.Check(AboutAction.Repository,new AboutMock{Payload="{\"private\":false,\"full_name\":\"other/PipiDesk\"}"},ct)==ProductInfo.Unpublished,"repo identity");
        Program.Check(await ProductInfo.Check(AboutAction.Repository,new AboutMock{Payload="{\"private\":true,\"full_name\":\"zhengo/PipiDesk\"}"},ct)==ProductInfo.Unpublished,"private project");
        Program.Check(await ProductInfo.Check(AboutAction.Update,new AboutMock{Status=HttpStatusCode.NotFound},ct)==ProductInfo.Unpublished,"unpublished release");
        Program.Check(await ProductInfo.Check(AboutAction.Update,new AboutMock{Payload="[]"},ct)==ProductInfo.NoBuild,"no release yet");
        var releases=new AboutMock{Payload="[{\"tag_name\":\"mac/v99.2.1\",\"draft\":false,\"prerelease\":false},{\"tag_name\":\"windows/v77.2.1\",\"draft\":false,\"prerelease\":true},{\"tag_name\":\"windows/v88.2.1\",\"draft\":true,\"prerelease\":false},{\"tag_name\":\"windows/v1.11.1\",\"draft\":false,\"prerelease\":false},{\"tag_name\":\"windows/v1.9.0\",\"draft\":false,\"prerelease\":false}]"};
        Program.Check((await ProductInfo.Check(AboutAction.Update,releases,ct)).Contains("1.11.1") && releases.Address==ProductInfo.Api+"/releases?per_page=100","platform and numeric update");
        bool blocked=false;
        try{await ProductInfo.Check(AboutAction.Site,new AboutMock{Status=HttpStatusCode.Redirect},ct);}catch(HttpRequestException){blocked=true;}
        Program.Check(blocked,"reject redirects");
    }
}
