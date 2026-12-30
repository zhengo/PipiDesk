using System;
using System.IO;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Json=System.Collections.Generic.Dictionary<string,object>;

namespace DotDesk.Pilot
{
    // Addresses and billing boundaries are not user-editable. No automatic failover.
    internal sealed class ModelRoute
    {
        internal readonly string Id,Name,Fee,Detail,Url,KeyLabel;
        internal readonly string[] Models;
        internal readonly bool Plan;
        ModelRoute(string id,string name,string url,string fee,string detail,string key,params string[] models){
            Id=id;Name=name;Url=url;Fee=fee;Detail=detail;Models=models;KeyLabel=key;
            Plan=id=="kimi-code" || id=="m-plan";
        }
        internal static readonly ModelRoute[] All={
            new ModelRoute("kimi-code","Kimi Code","https://api.kimi.com/coding/v1/chat/completions",
                "会员额度","使用本人 Kimi Code 权益和适用的加油包，受套餐及频率限制。仅用于个人交互式编程问答。请使用国内 Kimi Code 专用 Key。不会接入 Kimi Claw 历史。","会员 Key","k3.2-flash","k3.1-pro","kimi-for-coding"),
            new ModelRoute("m-plan","MiniMax M Plan","https://api.minimax.cn/v1/chat/completions",
                "套餐与积分包","先用 M Plan 套餐，额度用尽后可能继续扣积分包。可在平台关闭自动扣积分。仅限本人交互使用，请填 sk-cp- 开头的订阅 Key。","订阅 Key","MiniMax-M4"),
            new ModelRoute("coze","扣子",null,"平台积分","内置资源按 OAuth 应用创建者所属账户结算。方舟模型费用由接入点创建者承担。请确认有权使用这些额度。","Client ID"),
            new ModelRoute("bailian","阿里百炼",null,"API 单独计费","百炼应用调用可能消耗阿里云账户余额，工具可能另计费。免费额度用尽或到期后可能继续扣费，请核对控制台用量限制。","API Key"),
            new ModelRoute("deepseek","DeepSeek","https://api.deepseek.com/chat/completions",
                "API 单独计费","使用 DeepSeek 开放平台余额，按模型和用量结算。网页或 App 权益不能抵扣本入口。","API Key","deepseek-flash","deepseek-v4-pro"),
            new ModelRoute("doubao","豆包","https://ark.cn-beijing.volces.com/api/v3/chat/completions",
                "API 单独计费","使用火山方舟北京地域的模型推理服务，按方舟账户结算。请先确认已开通所选模型。豆包 App 会员不抵扣。","方舟 Key","doubao-seed-2-2-turbo-261215"),
            new ModelRoute("maas","百炼模型","https://dashscope.aliyuncs.com/compatible-mode/v1/chat/completions",
                "API 单独计费","使用北京地域百炼通用 Key。费用计入阿里云账户，原厂 App 会员不抵扣。部分模型需另行开通，免费额度耗尽后可能继续扣费。","API Key",
                "qwen3.8-flash","qwen3.7-plus","glm-5.4","kimi-k3.1-pro","MiniMax/MiniMax-M4","deepseek-v4.1-flash-1214")
        };
        internal static ModelRoute Find(string id){
            foreach(var r in All)if(r.Id==id)return r;
            throw new InvalidDataException();
        }
        internal void Check(Partner p){
            if(Array.IndexOf(Models,p.Target)<0 || p.Session!="" || p.Client!="" || p.Refresh!="")throw new InvalidDataException();
            string key=p.Access??"";
            if(!Regex.IsMatch(key,@"\A[A-Za-z0-9_.\-]{16,512}\z"))throw new PilotError("请核对 "+Name+" 的"+KeyLabel+"，仅填写密钥。");
            if(Id=="m-plan" && !key.StartsWith("sk-cp-",StringComparison.Ordinal))
                throw new PilotError("此处只接受 sk-cp- 开头的 M Plan 订阅 Key。");
            if(Id=="kimi-code" && !key.StartsWith("sk-kimi-",StringComparison.Ordinal))
                throw new PilotError("请使用 sk-kimi- 开头的 Kimi Code 国内会员 Key。");
            if(!Plan && (IsPlanKey(key) || (Id!="doubao" && !key.StartsWith("sk-",StringComparison.Ordinal))))
                throw new PilotError("请使用对应开放平台的按量 API Key，不能使用订阅 Key。");
        }
        internal static bool IsPlanKey(string key){
            return key.StartsWith("sk-cp-",StringComparison.OrdinalIgnoreCase) || key.StartsWith("sk-kimi-",StringComparison.OrdinalIgnoreCase) || key.StartsWith("sk-sp-",StringComparison.OrdinalIgnoreCase);
        }
    }
    internal sealed partial class Partner
    {
        internal ModelRoute Service {get{return ModelRoute.Find(Provider);}}
        internal bool Direct {get{return Service.Url!=null;}}
        // Only these local metering fields are serialized, never the in-memory turns.
        public int Limit,Month,Count,ConsentVersion;
        internal List<string> Turns=new List<string>();
        internal const int Policy=1;
        internal static int Period(DateTime time){return time.Year*100+time.Month;}
        internal int Used(DateTime now){return Month==Period(now)?Count:0;}
        internal bool Capped(DateTime now){return Limit>0 && Used(now)>=Limit;}
        internal string Meter {
            get{
                int count=Used(DateTime.Now);
                string suffix=Limit==0?"":count>=Limit?" · 已达上限":count*5>=Limit*4?" · 接近上限":"";
                return "本月 "+count+(Limit==0?"":"/"+Limit)+" 次"+suffix;
            }
        }
        internal void Reserve(DateTime time,bool confirmed,Action persist){
            if(Capped(time))throw new PilotError("已达到该连接的本月发送上限。没有发送。");
            if(ConsentVersion!=Policy && !confirmed)throw new PilotError("请先确认费用。");
            int old=Count,period=Month,consent=ConsentVersion;
            Count=checked(Used(time)+1);Month=Period(time);ConsentVersion=Policy;
            try{persist();}catch{Count=old;Month=period;ConsentVersion=consent;throw;}
        }
    }
    internal sealed partial class PartnerApi
    {
        async Task<string> Complete(Partner p,string prompt,CancellationToken ct){
            var lines=new List<object>();
            for(int i=0;i<p.Turns.Count;i++)lines.Add(new {role=i%2==0?"user":"assistant",content=p.Turns[i]});
            lines.Add(new {role="user",content=prompt});
            var body=new Json{{"model",p.Target},{"messages",lines},{"stream",false},{"max_tokens",4096}};
            string raw=await Post(p.Service.Url,p.Access,body,ct);
            var data=json.Deserialize<Json>(raw);
            object list;
            var choices=data!=null && data.TryGetValue("choices",out list)?list as IList:null;
            var choice=choices!=null && choices.Count==1?choices[0] as Json:null;
            object entry;
            var msg=choice!=null && choice.TryGetValue("message",out entry)?entry as Json:null;
            if(msg==null || Get(choice,"finish_reason")!="stop" || Get(msg,"role")!="assistant" || !(msg.ContainsKey("content") && msg["content"] is string))
                throw new PilotError("没有完整的文本回复。请先查看平台用量，草稿已保留。");
            string result=Get(msg,"content").Trim();
            // Some models place reasoning in an inline prefix instead of a separate field.
            int end=result.LastIndexOf("</think>",StringComparison.OrdinalIgnoreCase);
            if(end>=0)result=result.Substring(end+8).Trim();
            if(result.Length==0 || result.Length>100000 || result.IndexOf("<think",StringComparison.OrdinalIgnoreCase)>=0)
                throw new PilotError("未收到可显示的最终答复，请核对平台状态。");
            if(result.Length<=8000){
                p.Turns.Add(prompt);p.Turns.Add(result);
                if(p.Turns.Count>4)p.Turns.RemoveRange(0,2);
            }else p.Turns.Clear();
            return result;
        }
    }
}
