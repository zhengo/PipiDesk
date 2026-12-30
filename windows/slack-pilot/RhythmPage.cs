using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace DotDesk.Pilot
{
    internal sealed partial class OptionsDialog
    {
        bool showingExample,healthMode=true;
        static string SpanText(int seconds){
            if(seconds==0)return "0 分钟";
            if(seconds<60)return "不足 1 分钟";
            return (seconds>=3600?seconds/3600+" 小时 ":"")+(seconds/60%60)+" 分";
        }
        static TextBlock Caption(string text,double size=12,bool strong=false){
            return new TextBlock{Text=text,FontSize=size,FontWeight=strong?FontWeights.SemiBold:FontWeights.Normal,
                Foreground=new SolidColorBrush(strong?Color.FromRgb(49,42,32):Color.FromRgb(105,101,89)),
                HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        }
        void Overview(Digest d){
            var stats=new UniformGrid{Rows=1,Columns=3};
            string[] labels=healthMode?new[]{"完成率","确认完成","确认休息"}:new[]{"累计计时","最长连续","工作时段"};
            string[] values=healthMode?new[]{d.Completion,d.Done+" 次",d.Breaks+" 次"}:new[]{SpanText(d.Seconds),SpanText(d.Best),d.Blocks+" × 25 分"};
            for(int i=0;i<3;i++){
                var item=new StackPanel();
                item.Children.Add(Caption(labels[i]));
                item.Children.Add(new Viewbox{Height=24,StretchDirection=StretchDirection.DownOnly,Child=Caption(values[i],15,true)});
                stats.Children.Add(item);
            }
            list.Children.Add(new Border{Background=new SolidColorBrush(healthMode?Color.FromRgb(230,247,237):Color.FromRgb(255,248,223)),CornerRadius=new CornerRadius(11),
                Padding=new Thickness(3,7,3,6),Margin=new Thickness(0,5,0,9),Child=stats});
        }

        static void Place(Canvas box,FrameworkElement child,double x,double y){
            Canvas.SetLeft(child,x);Canvas.SetTop(child,y);box.Children.Add(child);
        }
        static void Tick(Canvas box,string text,double x,double y,double width){
            var tick=Caption(text,10);tick.Width=width;tick.TextAlignment=TextAlignment.Center;
            Place(box,tick,x,y);
        }
        void Heatmap(Digest d){
            var chart=new Canvas{Width=324};
            bool hourly=d.Mode==0 && (!healthMode || d.HourlyChoices),calendar=d.Mode==1 || (d.Mode==0 && !hourly);
            var hint=healthMode?(d.Done+d.Skip==0?"还没有点过完成或跳过":d.Mode==0 && calendar?"旧记录没有小时明细，按天显示":"移到方格上查看完成次数和比例"):"移到方格上查看累计工作时间";
            var detail=Caption(hint,12,true);
            detail.Tag="rhythm-detail";detail.Margin=new Thickness(0,5,0,5);
            var tones=Array.ConvertAll(healthMode?Poster.Greens:Poster.Tones,x=>(Brush)new BrushConverter().ConvertFromString(x));
            foreach(var tone in tones)tone.Freeze();
            const string weekdays="一二三四五六日";
            double side=hourly?11:calendar?30:9;
            if(hourly){
                chart.Height=109;
                for(int i=0;i<24;i+=3)Tick(chart,half?(i%12==0?12:i%12).ToString()+(i<12?"am":"pm"):i.ToString("00"),11+12.6*i,0,31);
                for(int i=0;i<7;i++)Tick(chart,weekdays[i].ToString(),0,16+i*13,14);
            }else if(calendar){
                for(int i=0;i<7;i++)Tick(chart,weekdays[i].ToString(),42+i*35,0,30);
            }else{
                chart.Height=202;
                for(int i=0;i<12;i++){
                    DateTime month=d.Start.AddMonths(i),anchor=Digest.First(d.Start.AddMonths(i<6?0:6),0);
                    double x=17+((month-anchor).Days/7)*11.2;
                    Tick(chart,month.Month+"月",x,i<6?0:102,26);
                }
                for(int i=0;i<2;i++)for(int j=0;j<7;j+=2)Tick(chart,weekdays[j].ToString(),0,i*102+15+j*11.8,14);
            }
            var today=DateTime.Today;
            for(DateTime date=d.Start;date<d.End;date=date.AddDays(1)){
                DayRow row;d.Values.TryGetValue(date,out row);
                var origin=d.Mode==2 && date.Month>6?d.Start.AddMonths(6):d.Start;
                int offset=(date-Digest.First(origin,0)).Days;
                for(int h=0;h<(hourly?24:1);h++){
                    int seconds=row==null?0:(hourly?row.Hours[h]:row.Seconds);
                    int level=Poster.Shade(row,hourly?h:-1,healthMode);
                    var cell=new Border{Tag="rhythm-cell",Background=tones[level],CornerRadius=new CornerRadius(calendar?5:2),
                        Width=side,Height=side,UseLayoutRounding=false};
                    if(!showingExample && date>today && level==0)cell.Opacity=.42;
                    if(calendar){
                        var day=Caption(date.Day.ToString(),12,true);
                        if(level>=4)day.Foreground=Brushes.White;
                        cell.Child=day;
                    }
                    string message=date.ToString("M 月 d 日")+"  "+(hourly?Habits.Format(h*60,half)+" 起  ·  ":"·  ")+
                        (seconds==0?"没有计时":SpanText(seconds));
                    if(healthMode){
                        int done=row==null?0:!hourly?row.Done:row.Completed==null?0:row.Completed[h];
                        int skip=row==null?0:!hourly?row.Skip:row.Skipped==null?0:row.Skipped[h];
                        message=date.ToString("M 月 d 日")+"  "+(hourly?Habits.Format(h*60,half)+"  ":"")+
                            (done+skip==0?"无回应":"完成 "+done+" / "+(done+skip)+" 次  ·  "+Digest.Rate(done,skip));
                    }
                    System.Windows.Automation.AutomationProperties.SetName(cell,message);
                    cell.MouseEnter+=delegate{detail.Text=message;cell.BorderBrush=Brushes.Black;cell.BorderThickness=new Thickness(1);};
                    cell.MouseLeave+=delegate{detail.Text=hint;cell.BorderThickness=new Thickness(0);};
                    if(hourly)Place(chart,cell,21+h*12.6,18+(date-d.Start).Days*13);
                    else if(calendar){
                        double y=18+offset/7*35;
                        Place(chart,cell,42+(offset%7)*35,y);chart.Height=y+side;
                    }else Place(chart,cell,19+(offset/7)*11.2,(date.Month>6?102:0)+17+(offset%7)*11.8);
                }
            }
            list.Children.Add(new Viewbox{Child=chart,Stretch=Stretch.Uniform});
            var key=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,9,0,0)};
            key.Children.Add(new Border{Background=tones[0],Width=12,Height=12,CornerRadius=new CornerRadius(3),Margin=new Thickness(2)});
            key.Children.Add(Caption(healthMode?" 无回应      0% ":" 无计时     短 "));
            for(int i=1;i<tones.Length;i++)key.Children.Add(new Border{Background=tones[i],Width=12,Height=12,CornerRadius=new CornerRadius(3),Margin=new Thickness(2)});
            key.Children.Add(Caption(healthMode?" 100%   ·   完成率":hourly?" 长  ·  每档 12 分钟":" 长  ·  每档 2 小时"));
            list.Children.Add(key);list.Children.Add(detail);
        }

        void ReportPage(){
            loadedReport=true;list.Children.Clear();
            Ui<ScrollViewer>("MyScroll").ScrollToTop();
            if(tracking.Parent!=null)((System.Windows.Controls.Panel)tracking.Parent).Children.Remove(tracking);
            var title=new DockPanel{Margin=new Thickness(0,5,0,3)};
            var sample=ActionButton(showingExample?"返回我的记录":"查看示例",delegate{showingExample=!showingExample;ReportPage();});
            DockPanel.SetDock(sample,Dock.Right);title.Children.Add(sample);
            var heading=Caption(showingExample?"示例数据":pet.Routine.Track?"我的节奏":"我的节奏 · 记录已关",16,true);
            heading.HorizontalAlignment=HorizontalAlignment.Left;title.Children.Add(heading);list.Children.Add(title);
            SortedDictionary<DateTime,DayRow> rows;
            bool broken=false;
            try{rows=pet.Storage==null?new SortedDictionary<DateTime,DayRow>():pet.Storage.History();}
            catch{rows=new SortedDictionary<DateTime,DayRow>();broken=true;}
            var d=showingExample?Sample(mode):new Digest(rows,period,mode);
            var views=new UniformGrid{Rows=1,Columns=2};
            var habits=ActionButton("健康习惯",delegate{healthMode=true;ReportPage();});
            var work=ActionButton("工作强度",delegate{healthMode=false;ReportPage();},!healthMode);
            if(healthMode){
                habits.Background=new SolidColorBrush(Color.FromRgb(25,118,85));habits.Foreground=Brushes.White;
            }
            views.Children.Add(habits);views.Children.Add(work);list.Children.Add(views);
            var nav=new UniformGrid{Rows=1,Columns=3};
            for(int i=0;i<3;i++){
                int n=i;
                nav.Children.Add(ActionButton(new[]{"周报","月报","年报"}[i],delegate{mode=n;period=DateTime.Today;ReportPage();},i==mode));
            }
            list.Children.Add(nav);
            var range=new DockPanel{Margin=new Thickness(0,3,0,1)};
            var prior=ActionButton("‹",delegate{period=Digest.Shift(d.Start,mode,-1);ReportPage();});
            var next=ActionButton("›",delegate{period=d.End;ReportPage();});
            prior.ToolTip="上一期";next.ToolTip="下一期";
            prior.IsEnabled=false;
            foreach(var row in rows){prior.IsEnabled=!showingExample && row.Key<d.Start;break;}
            next.IsEnabled=!showingExample && d.End<=DateTime.Today;
            DockPanel.SetDock(prior,Dock.Left);DockPanel.SetDock(next,Dock.Right);
            range.Children.Add(prior);range.Children.Add(next);range.Children.Add(Caption(d.Range,14,true));
            list.Children.Add(range);
            if(broken && !showingExample)Info(list,"无法读取本地记录，已停止写入。请先备份或检查统计文件。");
            else{
                Overview(d);Heatmap(d);
                if(healthMode){
                    var actions=new UniformGrid{Columns=3,Rows=2,Margin=new Thickness(0,2,0,2)};
                    for(int i=0;i<d.Actions.Length;i++){
                        var entry=Caption(Reminders.Labels[i]+"  "+d.Actions[i]+" 次",12,true);
                        actions.Children.Add(new Border{Child=entry,Background=new SolidColorBrush(Color.FromRgb(243,248,243)),
                            CornerRadius=new CornerRadius(6),Margin=new Thickness(2),Padding=new Thickness(1,4,1,4)});
                    }
                    list.Children.Add(actions);
                    Info(list,"绿色越深，完成率越高。只算点过完成或跳过的提醒。合并提醒算一次，各项活动分别计数。");
                }else Info(list,"橙色越深，累计工作时间越长，中间可能休息过。常看到一排深色？记得给自己留个空。");
                if(d.Days>0){
                    list.Children.Add(ActionButton(showingExample?"预览示例图":"预览分享图",delegate{Preview(d,showingExample);},true));
                    Info(list,"跳过 "+d.Skip+" 次 · 延后 "+d.Later+" 次 · 未操作 "+d.Miss+" 次");
                }
            }
            if(showingExample){Info(list,"示例只用于体验，不会写入你的记录。");return;}
            Row(list,"在本机记录工作节奏",tracking);
            Info(list,"保存后生效。按小时保存时长、完成和跳过次数，按天汇总活动。关闭后停止统计，已有记录留在本机。");
            if(pet.Routine.Track)Info(list,pet.Worker!=null?pet.Worker.Summary:pet.Summary);
            if(!healthMode)Info(list,"按工作时间估算，离开 5 分钟、锁屏或休息时中断连续计时。");
            if(rows.Count>0 || broken){
                var erase=ActionButton("清除节奏记录…",delegate{
                    if(MessageBox.Show(View,"保存设置后会关闭统计并清除所有节奏记录。已导出的图片、陪伴成长和聊天授权不受影响。确定继续？",
                        "清除本地记录",MessageBoxButton.OKCancel,MessageBoxImage.Warning,MessageBoxResult.Cancel)!=MessageBoxResult.OK)return;
                    Erasing=true;tracking.IsChecked=false;tracking.IsEnabled=false;
                    Fail("保存设置后清除记录，点右上角 × 可取消。");
                });
                erase.Foreground=Brushes.Sienna;list.Children.Add(erase);
            }
        }
    }
}
