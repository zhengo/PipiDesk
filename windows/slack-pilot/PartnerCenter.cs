using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace DotDesk.Pilot
{
    internal sealed partial class Panel
    {
        internal PartnerBook Partners=new PartnerBook();
        internal bool Damaged,Authorizing;
        internal void Redraw(){Draw();}
        internal Task<string> Consent(Login login,CancellationToken ct){return authorize(login,ct);}
        internal bool Busy {get{return connecting || sending || receiving || Authorizing;}}
        internal Func<IPartnerApi> Api=()=>new PartnerApi();
        internal Partner Current {get{return Partners.Current;}}
        internal bool Cloud {get{return Damaged || Current!=null;}}
        internal string Route {get{return Damaged?"连接异常":Current==null?"Slack 私信":Current.Label;}}
        sealed class Entry {internal string Draft,Source,Reply;internal bool Marked;}
        readonly Dictionary<string,Entry> memory=new Dictionary<string,Entry>();
        void LoadPartners(){
            if(pet.Storage==null)return;
            try{Partners=pet.Storage.LoadPartners();}catch{Damaged=true;}
        }
        void Store(){
            try{pet.Storage.SavePartners(Partners);}
            catch{throw new PilotError("本机未能保存连接，请检查目录权限并核对服务端状态。");}
        }
        void SaveSlots(BinaryWriter b){
            b.Write(Partners.Selected);b.Write(memory.Count);
            foreach(var pair in memory){
                b.Write(pair.Key);b.Write(pair.Value.Draft);b.Write(pair.Value.Source);b.Write(pair.Value.Reply);b.Write(pair.Value.Marked);
            }
            b.Write(Partners.Items.Count);
            foreach(var p in Partners.Items){
                b.Write(p.Slot);b.Write(p.Turns.Count);
                foreach(var line in p.Turns)b.Write(line);
            }
        }
        internal bool SameSlot=true;
        void LoadSlots(BinaryReader r){
            SameSlot=r.ReadString()==Partners.Selected && !Damaged;
            int count=r.ReadInt32();
            for(int i=0;i<count;i++){
                string key=r.ReadString();
                var e=new Entry{Draft=r.ReadString(),Source=r.ReadString(),Reply=r.ReadString(),Marked=r.ReadBoolean()};
                if(SameSlot && key!=Partners.Selected && (key=="" || Partners.Items.Exists(x=>x.Slot==key)))memory[key]=e;
            }
            int total=r.ReadInt32();
            if(total<0 || total>12)throw new InvalidDataException();
            for(int i=0;i<total;i++){
                string key=r.ReadString();
                var p=Partners.Items.Find(x=>x.Slot==key);
                int n=r.ReadInt32();
                if(n<0 || n>4 || n%2!=0)throw new InvalidDataException();
                for(int j=0;j<n;j++){
                    string line=r.ReadString();
                    if(SameSlot && p!=null && p.Direct)p.Turns.Add(line);
                }
            }
        }
        internal void UpdatePartners(PartnerBook next,string discard=null){
            if(Busy || Damaged || pet.Storage==null)throw new PilotError("请等当前收发或授权结束后再切换。");
            next.Validate();
            pet.Storage.SavePartners(next);ClearCost();
            string old=Partners.Selected;
            bool change=old!=next.Selected || old==discard;
            if(change){
                var bubble=pet.Bubble;
                memory[old]=new Entry{Draft=draft.Text,Source=bubble.Source,Reply=bubble.Recent,Marked=bubble.Unread};
                bubble.Clear();pet.Marked=false;
                if(pet.Worker!=null)pet.Worker.Send("clear");
            }
            if(discard!=null)memory.Remove(discard);
            Partners=next;
            if(!change){Draw();return;}
            Entry slot;
            if(memory.TryGetValue(Partners.Selected,out slot)){
                draft.Text=slot.Draft;pet.Bubble.Source=slot.Source;pet.Bubble.Recent=slot.Reply;
                pet.Bubble.Unread=slot.Marked;pet.Badge(slot.Marked);
                memory.Remove(Partners.Selected);
            }else draft.Clear();
            draft.CaretIndex=draft.Text.Length;
            Names();Setup(false);ShowRoute();Position();
            if(Expanded)CheckSaved();
        }
        void ShowRoute(){
            if(Damaged)Tell("智能体配置无法解密，已禁止发送。请先检查本机配置。",true);
            else if(Current!=null && Current.Direct)Tell(Current.Target+" · 仅保留本次运行最近两轮");
            else if(Current!=null)Tell(Current.Label+" · "+Current.Name+"   /   "+(Current.Session==""?"首次发送将创建会话":"继续上次 API 会话"));
            else if(Active)Tell("已切回 "+pet.Routine.Name+" · Slack 私信");
            else if(ResumeAvailable)Tell("已保存 Slack 授权，打开聊天时将核对连接。");
        }
        Partner pendingCost;
        void ClearCost(){
            pendingCost=null;
            Ui<Border>("ConsentBox").Visibility=Visibility.Collapsed;
            Ui<Grid>("SendBar").Visibility=Visibility.Visible;
        }
        void Billing(){
            var label=Ui<TextBlock>("FeeText");
            label.Text=Damaged?"连接异常，已停止发送":Current==null?"原伙伴 · 沿用对方平台规则，委派任务可能另计费":
                Current.Service.Fee+"  ·  "+Current.Meter;
            label.ToolTip=Current==null?"请核对 Slack 收件人。Dot 用量遵循相应 ChatGPT 套餐。":Current.Service.Detail;
            bool warn=Current!=null && (!Current.Service.Plan || Current.Capped(DateTime.Now) || Current.Limit>0 && Current.Used(DateTime.Now)*5>=Current.Limit*4);
            label.Foreground=warn?Brushes.SaddleBrown:Brushes.DarkSlateGray;
            Ui<Border>("FeeBadge").Background=warn?Brushes.Cornsilk:Brushes.Honeydew;
        }
        void RequestCost(Partner p){
            pendingCost=p;
            Ui<TextBlock>("FeeTitle").Text=p.Name+" · "+p.Service.Fee;
            Ui<TextBlock>("FeeDetail").Text=p.Service.Detail+(p.Direct?" 每次附带本次运行中该连接最近两轮文本。":"")+" 确认后记住此连接的选择。";
            Ui<Border>("ConsentBox").Visibility=Visibility.Visible;
            Ui<Grid>("SendBar").Visibility=Visibility.Collapsed;
            Ui<Button>("CancelCost").Focus();
        }
        void InitCost(){
            Ui<Button>("CancelCost").Click+=delegate{ClearCost();draft.Focus();};
            Ui<Button>("AcceptCost").Click+=async delegate{
                var p=pendingCost;
                ClearCost();
                if(p!=null && Expanded && Current==p && !ended)await AskPartner(true);
            };
        }
        async Task AskPartner(bool confirmed=false){
            if(Busy || Damaged || Current==null || String.IsNullOrWhiteSpace(draft.Text))return;
            if(draft.Text.Length>2000){Tell("一次最多 2000 个字符。",true);return;}
            var target=Current;
            if(pendingCost!=null || ended)return;
            if(target.NeedsApiKey){Tell("请在智能体中心更新百炼应用的按量 API Key，未发送。",true);return;}
            if(target.Capped(DateTime.Now)){Tell("达到本月上限，未发送。可在智能体中心管理。",true);return;}
            if(!confirmed && target.ConsentVersion!=Partner.Policy){RequestCost(target);return;}
            try{target.Reserve(DateTime.Now,confirmed,Store);}
            catch{Tell("未能保存发送计数，消息未发出。",true);return;}
            var ct=session.Token;
            sending=true;
            Tell(target.Label+" · 正在等待 "+target.Name+" 回复…");
            pet.Bubble.Dismiss(false);
            try{
                string answer;
                using(var api=Api())answer=await api.Ask(target,draft.Text,Store,ct);
                if(ended || ct.IsCancellationRequested || Current!=target)return;
                draft.Clear();sending=false;
                if(pin.IsChecked!=true)Fold();
                pet.Bubble.Arrive(target.Name+" · "+target.Label,answer);pet.Wave();
                Tell(target.Label+" · 已收到回复");
            }catch(Exception ex){
                if(ended || ct.IsCancellationRequested)return;
                sending=false;
                Tell(Friendly(ex,"未取得完整回复，请核对服务端状态。草稿保留，不会自动重发。"),true);
                if(!Expanded)pet.Note(target.Label+" · 请打开聊天查看");
            }
        }
        void DrawPartner(string guide){
            toggle.Visibility=refresh.Visibility=Visibility.Collapsed;
            foreach(var key in new[]{"Mention","Pause","Listen","Keys"})Ui<FrameworkElement>(key).Visibility=Visibility.Collapsed;
            send.Content=sending?"等待回复…":"发送";
            send.IsEnabled=!Damaged && !Busy && !String.IsNullOrWhiteSpace(draft.Text);
            send.ToolTip=guide;draft.IsReadOnly=sending;
            Ui<TextBlock>("ComposeKeys").Text=guide;
            if(pet.Settings!=null)pet.Settings.RefreshConnection();
        }
    }

    internal sealed partial class Companion
    {
        internal void OpenPartners(){
            if(Link!=null){hint.Dismiss();Link.Command("partners",true);return;}
            OpenSettings();Settings.GoPartners();
        }
    }

    internal sealed partial class OptionsDialog
    {
        readonly CancellationTokenSource partnerCancellation=new CancellationTokenSource();
        internal bool PartnerPending;
        StackPanel center;
        TextBlock feedback;
        void InitPartners(){
            center=Ui<StackPanel>("AgentList");
            Ui<TabControl>("Pages").SelectionChanged+=delegate{
                if(Ui<TabControl>("Pages").SelectedIndex==5 && center.Children.Count==0)PartnerList();
            };
            View.Closed+=delegate{partnerCancellation.Cancel();partnerCancellation.Dispose();};
        }
        internal void GoPartners(){
            Ui<TabControl>("Pages").SelectedIndex=5;View.Activate();
        }
        void Heading(string title){
            center.Children.Clear();Ui<ScrollViewer>("AgentScroll").ScrollToTop();
            center.Children.Add(new TextBlock{Text=title,FontSize=19,FontWeight=FontWeights.Bold,Margin=new Thickness(0,7,0,5)});
            feedback=new TextBlock{TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Sienna,Margin=new Thickness(0,3,0,5)};
        }
        void Status(string message){feedback.Text=message;}
        void Protect(Action operation){
            try{operation();}
            catch(PilotError e){Status(e.Message);}
            catch{Status("保存失败，请检查本机目录权限。");}
        }
        void PartnerList(){
            Heading("智能体中心");
            var panel=pet.Chat;
            if(panel.Damaged || pet.Storage==null){
                Info(center,"本机智能体配置不可用。为避免发错对象，无法切换连接。");return;
            }
            Info(center,"点「使用」切换，草稿与回复分开保留。");
            center.Children.Add(feedback);
            AddRow(null);foreach(var p in panel.Partners.Items)AddRow(p);
            ChoiceGroup("已有订阅","本人交互使用，需对应套餐的专用 Key。","kimi-code","m-plan");
            var pending=new StackPanel();
            pending.Children.Add(new TextBlock{Text="WorkBuddy  ·  暂未接入",FontWeight=FontWeights.SemiBold,Foreground=Brushes.DarkSlateGray});
            Info(pending,"需要平台批准本地助理权限。仅登录会员无法连接，额度归属待确认。");
            center.Children.Add(new Border{Tag="workbuddy-status",Child=pending,Background=new SolidColorBrush(Color.FromRgb(245,245,241)),CornerRadius=new CornerRadius(10),Margin=new Thickness(0,4,0,0),Padding=new Thickness(11,9,11,6)});
            ChoiceGroup("已发布的智能体","可能消耗创建者积分或按 API 计费。","coze","bailian");
            ChoiceGroup("按量付费模型","API 单独计费，个人 App 会员不抵扣。","deepseek","doubao","maas");
            Info(center,"首次发送前核对费用。程序不查询余额，也不会自动切换平台。原伙伴的 Slack 授权在「常规」管理。");
        }
        static int ReadLimit(TextBox field){
            int n;
            if(!Int32.TryParse(field.Text,out n) || n<0 || n>9999)throw new PilotError("每月上限请填写 0 到 9999 的整数。");
            return n;
        }
        void ChoiceGroup(string title,string info,params string[] ids){
            center.Children.Add(new TextBlock{Text=title,FontSize=14,FontWeight=FontWeights.Bold,Margin=new Thickness(0,12,0,1)});
            Info(center,info);
            var buttons=new WrapPanel{Margin=new Thickness(0,0,0,4)};
            foreach(string id in ids){
                var service=ModelRoute.Find(id);
                var button=ActionButton("＋ "+service.Name,delegate{PartnerForm(service.Id,null);},service.Plan);
                button.FontSize=12;button.Padding=new Thickness(9,7,9,7);button.ToolTip=service.Detail;
                buttons.Children.Add(button);
            }
            center.Children.Add(buttons);
        }
        void AddRow(Partner p){
            string slot=p==null?"":p.Slot;
            bool selected=slot==pet.Chat.Partners.Selected;
            var grid=new DockPanel();
            var controls=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
            if(!selected)controls.Children.Add(ActionButton("使用",delegate{
                Protect(delegate{
                    var copy=pet.Chat.Partners.Copy();copy.Selected=slot;
                    pet.Chat.UpdatePartners(copy);PartnerList();Status("已切换到 "+(p==null?pet.Routine.Name:p.Name)+"。");
                });
            },true));
            else controls.Children.Add(new TextBlock{Text="使用中",VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(3,0,9,0),Foreground=Brushes.SaddleBrown});
            if(p!=null)controls.Children.Add(ActionButton("管理",delegate{PartnerForm(p.Provider,p);}));
            DockPanel.SetDock(controls,Dock.Right);grid.Children.Add(controls);
            var labels=new StackPanel();
            labels.Children.Add(new TextBlock{Text=p==null?pet.Routine.Name:p.Name,TextTrimming=TextTrimming.CharacterEllipsis,FontSize=15,FontWeight=FontWeights.SemiBold});
            labels.Children.Add(new TextBlock{Text=p==null?"原伙伴 · Slack":p.Label+(p.Direct?" · "+p.Target:p.NeedsApiKey?" · 需更新密钥":""),TextWrapping=TextWrapping.Wrap,Foreground=Brushes.DimGray,FontSize=12,Margin=new Thickness(0,3,0,0)});
            labels.Children.Add(new TextBlock{Text=p==null?"沿用原平台规则":p.Service.Fee+" · "+p.Meter,TextWrapping=TextWrapping.Wrap,FontSize=11,Margin=new Thickness(0,2,0,0),Foreground=p==null || p.Service.Plan?Brushes.DarkSlateGray:Brushes.SaddleBrown});
            grid.Children.Add(labels);
            center.Children.Add(new Border{Child=grid,Background=new SolidColorBrush(selected?Color.FromRgb(255,244,205):Color.FromRgb(249,248,244)),CornerRadius=new CornerRadius(12),Margin=new Thickness(0,4,0,4),Padding=new Thickness(10,9,4,9)});
        }
        static TextBox Field(string text,int max){
            return new TextBox{Text=text,MaxLength=max,Width=210,Padding=new Thickness(5),IsUndoEnabled=false};
        }
        void PartnerForm(string provider,Partner old){
            bool edit=old!=null,coze=provider=="coze";
            var service=ModelRoute.Find(provider);
            bool direct=service.Url!=null;
            Heading((edit?"管理 ":"添加 ")+service.Name);
            center.Children.Add(new Border{Background=service.Plan?Brushes.Honeydew:Brushes.Cornsilk,CornerRadius=new CornerRadius(9),Padding=new Thickness(10),
                Child=new TextBlock{Text=service.Fee+"\n"+service.Detail,TextWrapping=TextWrapping.Wrap,FontSize=12,LineHeight=19,Foreground=service.Plan?Brushes.DarkSlateGray:Brushes.SaddleBrown}});
            var name=Field(edit?old.Name:coze?"扣子助手":provider=="bailian"?"百炼助手":provider=="m-plan"?"MiniMax":service.Name,12);
            var target=Field(edit?old.Target:"",96);
            var app=Field(edit?old.Client:"",112);
            var model=new ComboBox{Width=210,ItemsSource=service.Models,SelectedIndex=0,IsEnabled=!edit};
            var secret=new PasswordBox{Width=210,MaxLength=512,Padding=new Thickness(5)};
            Row(center,"伙伴名称",name);
            if(direct){
                if(edit)model.SelectedItem=old.Target;
                Row(center,"模型",model);
                Row(center,service.KeyLabel,secret);
                Info(center,"仅支持文本。会附带此连接最近两轮问答，退出程序清空。不会载入其他应用的对话、文件或工具。");
            }else{
                Row(center,coze?"Bot ID":"应用 ID",target);
                if(coze){
                    Row(center,"Client ID",app);
                    Info(center,"使用已发布为 API 的智能体。创建 PKCE 应用，勾选 chat 权限，填写下方本机测试回调。");
                    center.Children.Add(new TextBox{Text=Login.Redirect,IsReadOnly=true,BorderThickness=new Thickness(0),Background=Brushes.FloralWhite,Padding=new Thickness(5)});
                    Info(center,"授权将在系统浏览器完成。有效期内按需续期，失效后需再次授权。");
                }else{
                    Row(center,"API Key",secret);
                    Info(center,"使用百炼北京地域已发布的智能体应用及同一业务空间的专用 API Key。");
                }
            }
            var limit=Field(edit?old.Limit.ToString():"0",4);
            Row(center,"每月上限",limit);
            Info(center,(edit?old.Meter+"。":"")+"0 表示不限。按本机本月尝试发送次数计算，失败也计次，达到上限后停止发送。不能限制实际扣款金额。");
            if(edit){
                target.IsReadOnly=true;app.IsReadOnly=true;
                center.Children.Add(ActionButton("仅保存上限",delegate{
                    Protect(delegate{
                        var book=pet.Chat.Partners.Copy();var revised=old.Copy();revised.Limit=ReadLimit(limit);
                        book.Items[book.Items.IndexOf(old)]=revised;
                        pet.Chat.UpdatePartners(book);PartnerList();Status("已更新本月发送上限。");
                    });
                }));
                Info(center,"更新凭证会开始新会话，清空此连接的草稿和最近回复，下次发送需重新确认费用。");
            }
            Info(center,"凭据按当前 Windows 用户加密保存。保存不会发送消息。");
            var bar=new StackPanel{Orientation=Orientation.Horizontal};
            var save=ActionButton(coze?"去扣子授权":edit?"更新密钥":"保存连接",delegate{},true);
            bar.Children.Add(save);bar.Children.Add(ActionButton("返回",PartnerList));center.Children.Add(bar);
            center.Children.Add(feedback);
            if(edit){
                var manage=new StackPanel{Orientation=Orientation.Horizontal};
                manage.Children.Add(ActionButton("新会话",delegate{ChangePartner(old,false);}));
                manage.Children.Add(ActionButton("移除连接…",delegate{ChangePartner(old,true);}));
                center.Children.Add(manage);
            }
            save.Click+=async delegate{
                var panel=pet.Chat;
                if(PartnerPending || panel.Busy){Status("请等当前收发结束。");return;}
                Partner next=new Partner{Name=name.Text.Trim(),Provider=provider,Target=direct?(model.SelectedItem as string):target.Text.Trim(),Client=coze?app.Text.Trim():"",Access=coze?"":secret.Password.Trim()};
                var ct=partnerCancellation.Token;
                try{
                    next.Limit=ReadLimit(limit);
                    if(edit){next.Month=old.Month;next.Count=old.Count;}
                    next.Validate(coze);
                    if(!edit && panel.Partners.Items.Count>=12)throw new PilotError("最多可添加 12 个伙伴。");
                    if(panel.Partners.Items.Exists(x=>x!=old && x.Provider==next.Provider && (x.Name==next.Name || x.Target==next.Target)))
                        throw new PilotError("该平台已有相同名称或目标，请直接管理已有连接。");
                    if(edit && !Confirm("确认更新连接并清空该伙伴的本机草稿和最近回复？"))return;
                    if(coze){
                        PartnerPending=panel.Authorizing=true;
                        center.IsEnabled=false;Ui<Button>("Save").IsEnabled=false;
                        Status("正在等待浏览器授权，关闭设置可取消。");
                        var oauth=new Login(next.Client);
                        string code=await panel.Consent(oauth,ct);
                        ct.ThrowIfCancellationRequested();
                        using(var api=panel.Api())await api.Grant(next,oauth,code,ct);
                        ct.ThrowIfCancellationRequested();
                    }
                    var updated=panel.Partners.Copy();
                    if(edit){
                        updated.Items.Remove(old);
                        if(updated.Selected==old.Slot)updated.Selected=next.Slot;
                    }
                    updated.Items.Add(next);
                    panel.Authorizing=false;
                    panel.UpdatePartners(updated,edit?old.Slot:null);secret.Clear();PartnerList();
                    Status(edit?"连接已更新。":"连接已保存。点击「使用」才会切换伙伴。");
                }catch(PilotError err){Status(err.Message);}
                catch{Status("未完成连接，请检查授权、网络或本机目录权限。");}
                finally{PartnerPending=panel.Authorizing=false;center.IsEnabled=true;Ui<Button>("Save").IsEnabled=true;panel.Redraw();}
            };
        }
        bool Confirm(string message){
            return MessageBox.Show(View,message,"智能体中心",MessageBoxButton.OKCancel,MessageBoxImage.Question,MessageBoxResult.Cancel)==MessageBoxResult.OK;
        }
        void ChangePartner(Partner p,bool remove){
            if(remove && pet.Chat.Partners.Selected==p.Slot){Status("请先切换到其他伙伴，再移除当前连接。");return;}
            if(!Confirm((remove?"移除本机连接":"开始新会话")+"并清空「"+p.Name+"」的本机草稿和最近回复？平台上的授权和历史会保留。"))return;
            Protect(delegate{
                var book=pet.Chat.Partners.Copy();
                if(remove)book.Items.Remove(p);
                else{var next=p.Copy();next.Session="";next.Turns=new List<string>();book.Items[book.Items.IndexOf(p)]=next;}
                pet.Chat.UpdatePartners(book,p.Slot);PartnerList();Status(remove?"已移除本机连接。":"下次发送将开始新会话。");
            });
        }
    }
}
