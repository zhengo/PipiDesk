using System;
using System.IO;
using System.Windows.Forms;
using System.Reflection;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Linq;
[assembly:AssemblyVersion("0.15.1.0")]
[assembly:AssemblyTitle("PipiDesk Setup")]
internal static class Setup
{
    const string Label="PipiDesk · 0.15.1";
    const string Login="DotDesk / Desktop companion - start at sign-in";
    static string folder,shortcut,startup,exe;
    static byte[] data,license;
    static string Notice {get{return Path.Combine(folder,"LICENSE.txt");}}
    static bool OriginalNotice(){
        return File.Exists(Notice) && new FileInfo(Notice).Length==license.Length && File.ReadAllBytes(Notice).SequenceEqual(license);
    }
    static void Paths(string programs,string menu,string boot)
    {
        folder=Path.Combine(programs,"PipiDesk","0.15.1");
        exe=Path.Combine(folder,"PipiDesk.exe");
        shortcut=Path.Combine(menu,Label+".lnk");
        startup=Path.Combine(boot,"DotDesk.lnk");
    }
    static bool Match()
    {
        return File.Exists(exe) && new FileInfo(exe).Length==data.Length && File.ReadAllBytes(exe).SequenceEqual(data);
    }
    static bool Link(string name,string marker,bool create)
    {
        object w=null,s=null;
        try{
            w=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
            s=((dynamic)w).CreateShortcut(name);
            dynamic link=s;
            if(create){
                link.TargetPath=exe;link.Description=marker;link.WorkingDirectory=folder;link.Arguments="";link.Save();
            }
            return String.Equals((string)link.TargetPath,exe,StringComparison.OrdinalIgnoreCase) &&
                String.IsNullOrEmpty((string)link.Arguments) && (string)link.Description==marker;
        }finally{
            if(s!=null)Marshal.FinalReleaseComObject(s);
            if(w!=null)Marshal.FinalReleaseComObject(w);
        }
    }
    static void Install()
    {
        if(File.Exists(shortcut) && !Link(shortcut,Label,false))throw new IOException();
        Directory.CreateDirectory(folder);
        if(File.Exists(Notice) && !OriginalNotice())throw new IOException();
        if(!File.Exists(exe)){
            string temp=Path.Combine(folder,Guid.NewGuid().ToString("N")+".tmp");
            try{File.WriteAllBytes(temp,data);File.Move(temp,exe);}
            finally{if(File.Exists(temp))File.Delete(temp);}
        }
        if(!Match())throw new IOException();
        if(!File.Exists(Notice)){
            using(var file=new FileStream(Notice,FileMode.CreateNew,FileAccess.Write))file.Write(license,0,license.Length);
        }
        if(!File.Exists(shortcut)){
            Directory.CreateDirectory(Path.GetDirectoryName(shortcut));
            Link(shortcut,Label,true);
        }
        if(!Link(shortcut,Label,false))throw new IOException();
    }
    static void Remove()
    {
        if(!Match())throw new IOException();
        File.Delete(exe);
        if(OriginalNotice())File.Delete(Notice);
        if(File.Exists(shortcut) && Link(shortcut,Label,false))File.Delete(shortcut);
        if(File.Exists(startup) && Link(startup,Login,false))File.Delete(startup);
        if(!Directory.EnumerateFileSystemEntries(folder).Any())Directory.Delete(folder);
    }
    static int Test()
    {
        string dir=Path.Combine(Path.GetTempPath(),"DotDeskSetup-"+Guid.NewGuid().ToString("N"));
        Paths(dir,dir,dir);
        Install();Install();
        if(!OriginalNotice())return 5;
        Link(startup,Login,true);
        Remove();
        if(File.Exists(exe)||File.Exists(Notice)||File.Exists(shortcut)||File.Exists(startup))return 2;
        Directory.CreateDirectory(folder);
        File.WriteAllText(Notice,"keep");
        try{Install();return 6;}catch(IOException){}
        if(File.Exists(exe)||File.ReadAllText(Notice)!="keep")return 7;
        File.Delete(Notice);
        File.WriteAllText(exe,"keep");
        try{Install();return 3;}catch(IOException){}
        if(File.ReadAllText(exe)!="keep")return 4;
        File.Delete(exe);Directory.Delete(folder);Directory.Delete(Path.GetDirectoryName(folder));Directory.Delete(dir);
        return 0;
    }
    [STAThread]static int Main(string[] args)
    {
        bool test=args.Length==1 && args[0]=="--self-test";
        try{
            using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("payload")){
                using(var memory=new MemoryStream()){s.CopyTo(memory);data=memory.ToArray();}
            }
            using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("LICENSE")){
                using(var memory=new MemoryStream()){s.CopyTo(memory);license=memory.ToArray();}
            }
            if(test)return Test();
            Paths(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs"),
                Environment.GetFolderPath(Environment.SpecialFolder.Programs),Environment.GetFolderPath(Environment.SpecialFolder.Startup));
            if(Match()){
                var answer=MessageBox.Show("已安装。选择「是」启动，选择「否」卸载，选择「取消」退出。",Label,MessageBoxButtons.YesNoCancel);
                if(answer==DialogResult.Cancel)return 0;
                if(answer==DialogResult.No){
                    if(MessageBox.Show("请先退出桌面小皮。卸载此版本和对应的快捷方式？\n本机偏好和授权会保留。如要清除授权，请先在设置中断开。",Label,MessageBoxButtons.OKCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.OK){
                        Remove();MessageBox.Show("已卸载此版本。",Label);
                    }
                    return 0;
                }
            }else if(MessageBox.Show("将桌面小皮安装到当前用户的应用目录并启动？\n\n"+folder+"\n\n添加开始菜单快捷方式，默认不开机启动。\n可选连接已有订阅、Slack 或智能体。使用 API 可能单独计费。\n请先退出其他版本。再次打开安装包可卸载。",Label,MessageBoxButtons.OKCancel)!=DialogResult.OK)return 0;
            Install();
            Process.Start(new ProcessStartInfo(exe){WorkingDirectory=folder,UseShellExecute=false});return 0;
        }catch(Exception){
            if(!test)MessageBox.Show("操作未完成。请关闭运行中的小皮，并检查目录权限和同名文件。",Label);
            return 1;
        }
    }
}
