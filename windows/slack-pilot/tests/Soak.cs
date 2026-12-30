using System;
using System.Windows.Threading;
using System.Diagnostics;
using System.Threading.Tasks;
using System.IO;
using System.Runtime.InteropServices;
using DotDesk.Pilot;
class Soak{
 [DllImport("user32.dll")]static extern int GetGuiResources(IntPtr proc,int mode);
 static void Mark(string name){
    using(var p=Process.GetCurrentProcess()){
      Console.WriteLine("{0,-16} WS={1,6:F2} Private={2,6:F2} Managed={3,6:F2} Handles={4} GDI={5} USER={6} CPUms={7}",name,p.WorkingSet64/1048576d,p.PrivateMemorySize64/1048576d,GC.GetTotalMemory(false)/1048576d,p.HandleCount,GetGuiResources(p.Handle,0),GetGuiResources(p.Handle,1),p.TotalProcessorTime.TotalMilliseconds);
    }
 }
 static int result=1;
 [STAThread]static int Main(){
    // Use the same deferred UI initialization as the application.
    var d=Dispatcher.CurrentDispatcher;
    var folder=Path.GetFullPath("test-"+Guid.NewGuid().ToString("N"));
    var link=new StartupLink(folder);
    var pet=new Companion(()=>{throw new Exception();},(l,t)=>{throw new Exception();},null,link);
    pet.DesiredKey=0;
    pet.Routine.Schedule=false;
    pet.Prefs.Hints=true;pet.Prefs.OnTop=false;
    pet.Show();
    DotDesk.Desktop.Move(pet.Handle,new System.Drawing.Point(130,210));
    d.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(async delegate{
        try{
          await Task.Delay(4000);Mark("idle");
          for(int n=1;n<=500;n++){
            pet.Motion.Pose((n%45)/45.0,1);
            if(n%50==0){pet.DressUp(1+(n/50)%7);await Task.Delay(5);}
          }
          pet.Motion.Reset();pet.DressUp(1);Mark("after 500 frames");
          pet.ShowReminder("喝水");await Task.Delay(200);pet.HideReminder();Mark("after reminder");pet.Chat.Show(false);await Task.Delay(350);Mark("panel open");pet.Chat.Fold();await Task.Delay(300);Mark("folded");
          for(int block=1;block<=6;block++){
            for(int i=0;i<20;i++){
              pet.Chat.Show(false);pet.Chat.Fold();
              pet.Bubble.Arrive("test","offline");pet.Bubble.Dismiss(true);
              pet.ShowReminder("喝水");pet.HideReminder();
              if(i%4==0){
                var opts=new OptionsDialog(pet,link);
                opts.View.ShowActivated=false;opts.View.Opacity=0;opts.View.Show();opts.View.Close();
              }
              await Task.Delay(10);
            }
            await Task.Delay(400);
            Mark("cycle "+(20*block));
            // Diagnostic only, to distinguish managed garbage from retained objects.
            GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();await Task.Delay(400);
            Mark("after GC "+(20*block));
          }
          result=0;
        }catch(Exception ex){Console.Error.WriteLine(ex);}
        finally{pet.Close();d.BeginInvokeShutdown(DispatcherPriority.Normal);}
    }));
    Dispatcher.Run();
    return result;
 }
}
