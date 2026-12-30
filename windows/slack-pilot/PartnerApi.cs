using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Json=System.Collections.Generic.Dictionary<string,object>;

namespace DotDesk.Pilot
{
    // Slot IDs are local. No Slack credentials or message text in this store.
    internal sealed partial class Partner
    {
        public string Slot=Guid.NewGuid().ToString("N"),Name="",Provider="",Target="",Client="";
        public string Access="",Refresh="",Session="";
        public long Expiry=0;
        internal bool Coze {get{return Provider=="coze";}}
        internal string Label {get{return Service.Name;}}
        internal Partner Copy(){return (Partner)MemberwiseClone();}
        internal bool NeedsApiKey {get{return Provider=="bailian" && ModelRoute.IsPlanKey(Access??"");}}
        internal void Validate(bool pending=false,bool stored=false){
            if(String.IsNullOrWhiteSpace(Name) || Name.Length>12 || Array.Exists(Name.ToCharArray(),char.IsControl))
                throw new PilotError("请给伙伴起一个 1 到 12 字的名字。");
            if(!Regex.IsMatch(Slot??"",@"\A[a-f0-9]{32}\z") || !Regex.IsMatch(Session??"",@"\A[A-Za-z0-9_-]{0,160}\z"))
                throw new InvalidDataException();
            if(Limit<0 || Limit>9999 || Count<0 || Count>10000000)throw new InvalidDataException();
            if(Direct)Service.Check(this);
            else if(Coze){
                if(!Regex.IsMatch(Target??"",@"\A[0-9]{6,32}\z"))throw new PilotError("请填写扣子 Bot ID，只填数字。");
                if(!Regex.IsMatch(Client??"",@"\A[A-Za-z0-9_-]{4,100}\.app\.coze\z"))throw new PilotError("请填写扣子 PKCE 应用的 Client ID，以 .app.coze 结尾。");
                if(!pending && (String.IsNullOrWhiteSpace(Refresh) || Expiry<=0))throw new InvalidDataException();
            }else if(Provider=="bailian"){
                if(!Regex.IsMatch(Target??"",@"\A[A-Za-z0-9_-]{6,96}\z") || Target.StartsWith("sk-"))throw new PilotError("请填写百炼应用 ID，不能填模型名或密钥。");
                if((!stored && NeedsApiKey) || !Regex.IsMatch(Access??"",@"\Ask-[A-Za-z0-9_.-]{12,256}\z"))throw new PilotError("请填写北京地域的百炼 API Key。");
            }else throw new InvalidDataException();
            if(!pending && !Regex.IsMatch(Access??"",@"\A[!-~]{1,8192}\z"))throw new InvalidDataException();
        }
    }

    internal sealed class PartnerBook
    {
        public string Selected="";
        public List<Partner> Items=new List<Partner>();
        internal Partner Current {get{return Items.Find(x=>x.Slot==Selected);}}
        internal void Validate(){
            var ids=new HashSet<string>();
            if(Items==null || Items.Count>12)throw new InvalidDataException();
            foreach(var x in Items){x.Validate(stored:true);if(!ids.Add(x.Slot))throw new InvalidDataException();}
            if(Selected!="" && Current==null)throw new InvalidDataException();
        }
        internal PartnerBook Copy(){return new PartnerBook{Selected=Selected,Items=new List<Partner>(Items)};}
    }

    internal sealed partial class Profile
    {
        string PartnersFile{get{return Path.Combine(root,"partners-v1.dpapi");}}
        static readonly byte[] salt=Encoding.ASCII.GetBytes("DotDesk/Partners/1");
        internal PartnerBook LoadPartners(){
            byte[] encrypted;
            try{
                if(new FileInfo(PartnersFile).Length>524288)throw new InvalidDataException();
                encrypted=File.ReadAllBytes(PartnersFile);
            }catch(FileNotFoundException){return new PartnerBook();}
            catch(DirectoryNotFoundException){return new PartnerBook();}
            var bytes=ProtectedData.Unprotect(encrypted,salt,DataProtectionScope.CurrentUser);
            try{var book=new JavaScriptSerializer().Deserialize<PartnerBook>(Encoding.UTF8.GetString(bytes));book.Validate();return book;}
            finally{Array.Clear(bytes,0,bytes.Length);}
        }
        internal void SavePartners(PartnerBook book){
            book.Validate();
            var bytes=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(book));
            try{Commit(PartnersFile,ProtectedData.Protect(bytes,salt,DataProtectionScope.CurrentUser));}
            finally{Array.Clear(bytes,0,bytes.Length);}
        }
    }

    internal interface IPartnerApi : IDisposable
    {
        Task Grant(Partner partner,Login login,string code,CancellationToken ct);
        Task<string> Ask(Partner partner,string prompt,Action persist,CancellationToken ct);
    }

    internal sealed partial class PartnerApi : IPartnerApi
    {
        const string TokenUrl="https://api.coze.cn/api/permission/oauth2/token";
        readonly HttpClient api;
        readonly JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=2097152,RecursionLimit=48};
        internal PartnerApi():this(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false}){}
        internal PartnerApi(HttpMessageHandler handler){
            api=new HttpClient(handler){Timeout=TimeSpan.FromSeconds(100),MaxResponseContentBufferSize=2097152};
        }
        public void Dispose(){api.Dispose();}
        static string Get(Json data,string key){return Slack.Value(data,key)??"";}
        static long Number(Json data,string key){
            long n;object v;
            return data!=null && data.TryGetValue(key,out v) && long.TryParse(Convert.ToString(v),out n)?n:0;
        }
        async Task<string> Post(string url,string key,object body,CancellationToken ct){
            using(var req=new HttpRequestMessage(HttpMethod.Post,url)){
                req.Headers.UserAgent.ParseAdd("PipiDesk/"+ProductInfo.Build);
                if(key!=null)req.Headers.Authorization=new AuthenticationHeaderValue("Bearer",key);
                req.Content=new StringContent(json.Serialize(body),Encoding.UTF8,"application/json");
                using(var response=await api.SendAsync(req,ct)){
                    int code=(int)response.StatusCode;
                    if(code==401 || code==403)throw new PilotError("授权失效或权限不足，请在智能体中心更新连接。");
                    if(code==429)throw new PilotError("调用过于频繁或额度不足，请稍后再试。");
                    if(!response.IsSuccessStatusCode)throw new PilotError("服务返回 "+code+"，请检查应用发布状态、地域和会话。");
                    return await response.Content.ReadAsStringAsync();
                }
            }
        }
        async Task Token(Partner p,object body,CancellationToken ct){
            var d=json.Deserialize<Json>(await Post(TokenUrl,null,body,ct));
            var next=p.Copy();
            next.Access=Get(d,"access_token");next.Refresh=Get(d,"refresh_token");next.Expiry=Number(d,"expires_in");
            if(next.Expiry<=DateTimeOffset.UtcNow.ToUnixTimeSeconds() || next.Refresh=="" || next.Access=="")
                throw new PilotError("扣子授权无效或已过期，请在智能体中心重新授权。");
            next.Validate();p.Access=next.Access;p.Refresh=next.Refresh;p.Expiry=next.Expiry;
        }
        public async Task Grant(Partner p,Login login,string code,CancellationToken ct){
            p.Validate(true);
            if(!p.Coze || !login.Coze || p.Client!=login.Client || String.IsNullOrEmpty(code))throw new InvalidDataException();
            await Token(p,new {client_id=p.Client,grant_type="authorization_code",code=code,code_verifier=login.Verifier,redirect_uri=Login.Redirect},ct);
        }
        public async Task<string> Ask(Partner p,string prompt,Action persist,CancellationToken ct){
            p.Validate();
            if(String.IsNullOrWhiteSpace(prompt) || prompt.Length>2000)throw new PilotError("请输入 1 到 2000 个字符。");
            if(p.Direct)return await Complete(p,prompt,ct);
            if(!p.Coze){
                var input=new Json{{"prompt",prompt}};
                if(p.Session!="")input["session_id"]=p.Session;
                string body=await Post("https://dashscope.aliyuncs.com/api/v1/apps/"+p.Target+"/completion",p.Access,
                    new{input=input,parameters=new Json(),debug=new Json()},ct);
                object output;
                var data=json.Deserialize<Json>(body);
                if(!data.TryGetValue("output",out output))throw new PilotError("百炼未返回有效结果，请检查应用 ID 和会话。");
                var result=output as Json;
                return Finish(p,Get(result,"text"),Get(result,"session_id"),persist);
            }
            if(p.Expiry<=DateTimeOffset.UtcNow.ToUnixTimeSeconds()+90){
                await Token(p,new {grant_type="refresh_token",client_id=p.Client,refresh_token=p.Refresh},ct);
                persist();
            }
            var url="https://api.coze.cn/v3/chat"+(p.Session==""?"":"?conversation_id="+p.Session);
            // Buffer bounded SSE and surface only complete assistant answers, never tool output.
            string stream=await Post(url,p.Access,new {bot_id=p.Target,user_id=p.Slot,stream=true,auto_save_history=true,
                additional_messages=new[]{new{role="user",content_type="text",content=prompt}}},ct);
            var answers=new List<string>();
            string session=p.Session,chat="",kind="";
            bool completed=false;
            using(var reader=new StringReader(stream)){
                string line;
                while((line=reader.ReadLine())!=null){
                    if(line.StartsWith("event:")){kind=line.Substring(6).Trim();continue;}
                    if(!line.StartsWith("data:"))continue;
                    if(kind=="error" || kind=="conversation.chat.failed" || kind=="conversation.chat.requires_action" || kind=="conversation.chat.canceled")
                        throw new PilotError("扣子未完成，请检查权限、额度，或是否需要交互工具。");
                    if(kind!="conversation.message.completed" && kind!="conversation.chat.created" && kind!="conversation.chat.completed")continue;
                    var d=json.Deserialize<Json>(line.Substring(5).Trim());
                    string id=Get(d,"conversation_id"),bot=Get(d,"bot_id"),turn=Get(d,kind=="conversation.message.completed"?"chat_id":"id");
                    if((bot!="" && bot!=p.Target) || (id!="" && session!="" && id!=session) || (turn!="" && chat!="" && turn!=chat))
                        throw new PilotError("回复身份或会话不匹配，已停止显示。");
                    if(id!="")session=id;if(turn!="")chat=turn;
                    if(kind=="conversation.chat.completed")completed=true;
                    else if(kind=="conversation.message.completed" && Get(d,"role")=="assistant" && Get(d,"type")=="answer" && Get(d,"content_type")=="text")
                        answers.Add(Get(d,"content"));
                }
            }
            if(!completed)throw new PilotError("扣子未返回完整结果，请核对授权和已发布的 Bot ID。");
            return Finish(p,String.Join("\n\n",answers),session,persist);
        }
        static string Finish(Partner p,string answer,string id,Action persist){
            if(!Regex.IsMatch(id,@"\A[A-Za-z0-9_-]{1,160}\z") || String.IsNullOrWhiteSpace(answer) || answer.Length>100000)
                throw new PilotError("未取得可显示的文本回复或有效会话，请到平台核对。");
            if(p.Session!=id){p.Session=id;persist();}
            return answer;
        }
    }
}
