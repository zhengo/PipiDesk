using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace DotDesk.Pilot
{
    internal enum AboutAction { Site, Repository, Update }

    // Only bundled, fixed destinations may reach the browser. Never follow a URL from a response.
    internal static class ProductInfo
    {
        internal const string Repo="zhengo/PipiDesk";
        internal const string Git="https://github.com/"+Repo;
        internal const string Api="https://api.github.com/repos/"+Repo;
        internal static readonly string Website=LoadSite();
        internal static readonly string Build=typeof(ProductInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>().InformationalVersion;
        internal static readonly Version Number=Version.Parse(Build.Split('-')[0]);
        internal const string NotReady="官网正在筹备中，敬请期待";
        internal const string Unpublished="尚未找到公开仓库，请在项目公开后重试。";
        internal const string NoBuild="尚无可核对的 Windows 正式版。";
        static string LoadSite(){
            using(var reader=new StreamReader(typeof(ProductInfo).Assembly.GetManifestResourceStream("product.json"))){
                var data=new JavaScriptSerializer().Deserialize<Map>(reader.ReadToEnd());
                var site=(Map)data["website"];
                if((string)site["policy"]!="manual-ready" || (string)site["url"]!="https://duorb.com/pipidesk/")
                    throw new InvalidDataException();
                return (string)site["url"];
            }
        }
        static object Field(Map data,string key){
            object result;return data!=null && data.TryGetValue(key,out result)?result:null;
        }
        internal static Version Newest(object[] releases){
            Version best=null;
            foreach(var item in releases){
                var r=item as Map;
                if(!Equals(Field(r,"draft"),false) || !Equals(Field(r,"prerelease"),false))continue;
                var match=Regex.Match(Field(r,"tag_name") as string??"", @"\Awindows/v([0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5})\z");
                Version number;
                if(match.Success && Version.TryParse(match.Groups[1].Value,out number) && (best==null || number>best))best=number;
            }
            return best;
        }
        internal static string Describe(Version available){
            if(available==null)return NoBuild;
            if(available>Number)return "发现 Windows 正式版 "+available+"。请先查看发布说明。";
            if(available==Number && Build.Contains("-"))return "同版本正式版 "+available+" 已发布，当前为内测版。";
            return "未发现更高版本。当前公开的 Windows 正式版为 "+available+"。";
        }
        internal static async Task<string> Check(AboutAction action,HttpMessageHandler handler,CancellationToken ct){
            using(var client=new HttpClient(handler)){
                client.DefaultRequestHeaders.UserAgent.ParseAdd("PipiDesk");
                client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
                client.Timeout=TimeSpan.FromSeconds(9);
                bool site=action==AboutAction.Site;
                client.MaxResponseContentBufferSize=site?4096:2097152;
                string endpoint=site?Website+"ready.json":action==AboutAction.Update?Api+"/releases?per_page=100":Api;
                using(var response=await client.GetAsync(endpoint,ct)){
                    if(response.StatusCode==HttpStatusCode.NotFound)return site?NotReady:Unpublished;
                    if(response.StatusCode==HttpStatusCode.Forbidden || (int)response.StatusCode==429)return "请求受到限制，请稍后重试。";
                    if(response.StatusCode!=HttpStatusCode.OK)throw new HttpRequestException();
                    var body=await response.Content.ReadAsStringAsync();
                    ct.ThrowIfCancellationRequested();
                    var parser=new JavaScriptSerializer{RecursionLimit=24};
                    if(action==AboutAction.Update){
                        var rows=parser.DeserializeObject(body) as object[];
                        if(rows==null)throw new InvalidDataException();
                        if(response.Headers.Contains("Link") && String.Join(",",response.Headers.GetValues("Link")).Contains("rel=\"next\""))
                            return "发布记录较多，请到 GitHub 核对 Windows 版本。";
                        return Describe(Newest(rows));
                    }
                    Map data;
                    try{data=parser.Deserialize<Map>(body);}catch{if(site)return NotReady;throw;}
                    if(site)return Equals(Field(data,"product"),"pipidesk") && Equals(Field(data,"ready"),true)?Website:NotReady;
                    return Equals(Field(data,"private"),false) && String.Equals(Field(data,"full_name") as string,Repo,StringComparison.OrdinalIgnoreCase)?Git:Unpublished;
                }
            }
        }
    }

    internal sealed partial class OptionsDialog
    {
        internal Func<HttpMessageHandler> AboutClient=()=>new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false,UseDefaultCredentials=false};
        internal Action<string> AboutBrowser=url=>Process.Start(new ProcessStartInfo(url){UseShellExecute=true,Verb="open"});
        CancellationTokenSource aboutRequest;
        void InitAbout(){
            Ui<TextBlock>("BuildNumber").Text="v"+ProductInfo.Build;
            Ui<TextBlock>("BuildChannel").Text=ProductInfo.Build.Contains("-personal")?"Windows x64  ·  个人内测版":ProductInfo.Build.Contains("-")?"Windows x64  ·  预览版":"Windows x64  ·  正式版";
            Ui<TextBlock>("SiteDomain").Text=ProductInfo.Website.Substring(8);
            Ui<TextBlock>("GitProject").Text=ProductInfo.Repo;
            Ui<Button>("CheckUpdate").Click+=async delegate{await Visit(AboutAction.Update);};
            Ui<Button>("OpenRepo").Click+=async delegate{await Visit(AboutAction.Repository);};
            Ui<Button>("OpenSite").Click+=async delegate{await Visit(AboutAction.Site);};
            Ui<Button>("ViewRelease").Click+=delegate{LaunchAbout(ProductInfo.Git+"/releases");};
            var pages=Ui<TabControl>("Pages");
            pages.SelectionChanged+=delegate{
                bool active=Ui<TabItem>("AboutTab").IsSelected;
                Ui<FrameworkElement>("SettingsFooter").Visibility=active?Visibility.Collapsed:Visibility.Visible;
                if(active){
                    var portrait=Ui<ContentControl>("AboutPet");
                    if(portrait.Content==null)portrait.Content=new Character();
                }else if(aboutRequest!=null)aboutRequest.Cancel();
            };
            View.Closed+=delegate{if(aboutRequest!=null)aboutRequest.Cancel();};
        }
        void LaunchAbout(string url){
            var hint=Ui<TextBlock>("AboutMessage");
            try{AboutBrowser(url);hint.Text="已请求系统浏览器打开页面。";}
            catch{hint.Text="无法打开页面，请检查系统默认浏览器。";}
        }
        async Task Visit(AboutAction action){
            if(aboutRequest!=null)return;
            var hint=Ui<TextBlock>("AboutMessage");
            var notes=Ui<Button>("ViewRelease");
            notes.Visibility=Visibility.Collapsed;
            var buttons=new[]{Ui<Button>("OpenRepo"),Ui<Button>("OpenSite"),Ui<Button>("CheckUpdate")};
            foreach(var b in buttons){b.IsEnabled=false;b.Opacity=.55;}
            hint.Text=action==AboutAction.Update?"正在检查 Windows 正式版…":"正在确认页面是否可用…";
            using(var request=new CancellationTokenSource()){
                aboutRequest=request;
                try{
                    var result=await ProductInfo.Check(action,AboutClient(),request.Token);
                    request.Token.ThrowIfCancellationRequested();
                    if(result==ProductInfo.Website || result==ProductInfo.Git)LaunchAbout(result);
                    else{
                        hint.Text=result;
                        if(action==AboutAction.Update && result!=ProductInfo.Unpublished && result!=ProductInfo.NoBuild && !result.StartsWith("请求受到"))
                            notes.Visibility=Visibility.Visible;
                    }
                }catch{hint.Text=request.IsCancellationRequested?"已取消检查。":"暂时无法确认，请检查网络后重试。";}
                finally{
                    aboutRequest=null;
                    foreach(var b in buttons){b.IsEnabled=true;b.Opacity=1;}
                }
            }
        }
    }
}
