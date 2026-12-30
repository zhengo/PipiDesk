using System;
using System.Drawing;
using System.Windows.Threading;
using Forms=System.Windows.Forms;
namespace DotDesk.Pilot
{
    internal sealed partial class Companion
    {
        readonly DispatcherTimer stepper=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(34)};
        Point? anchor;
        Point startAt,target;
        int frames,still;
        bool left,manual;
        internal static Point Destination(Point center,bool west,int pixels,Size size,Rectangle work)
        {
            return Desktop.Constrain(new Point(center.X+(west?-pixels:pixels),center.Y),size,work);
        }
        bool CanWalk()
        {
            if((!manual && !Routine.WalkAround) || !Motion.Enabled || Motion.Sleeping || Quiet() || UsingMenu || hover ||
               HasSettings || ChatOpen || Speaking || Notice!=null && Notice.IsVisible)return false;
            if(manual)return true;
            var near=Desktop.Rect(Handle);
            near.Inflate(near.Width,near.Height/2);
            return !near.Contains(Forms.Cursor.Position);
        }
        void ResetWalk(){manual=false;Motion.Reset();stepper.Stop();anchor=null;still=0;}
        internal void WalkNow()
        {
            if(ended)return;
            Display();
            if(!Motion.Enabled){Note("请先开启动效");return;}
            if(Motion.Sleeping)Motion.Rest(false);
            manual=true;
            if(!CanWalk()){manual=false;Note("请先收起窗口或结束专注");return;}
            still=0;
            var r=Desktop.Rect(Handle);
            var work=Forms.Screen.FromHandle(Handle).WorkingArea;
            startAt=r.Location;target=Destination(startAt,r.Left-work.Left>work.Right-r.Right,r.Width,r.Size,work);
            frames=0;stepper.Start();
        }
        void WalkTick()
        {
            if(stepper.IsEnabled)return;
            if(!CanWalk()){still=0;return;}
            if(++still<15)return;
            still=0;
            var r=Desktop.Rect(Handle);
            if(!anchor.HasValue)anchor=r.Location;
            left=!left;
            startAt=r.Location;
            target=anchor.Value==startAt?Destination(startAt,left,r.Width,r.Size,Forms.Screen.FromHandle(Handle).WorkingArea):anchor.Value;
            if(startAt!=anchor.Value)left=!left;
            if(target==startAt)return;
            frames=0;stepper.Start();
        }
        void Step(object sender,EventArgs e)
        {
            if(ended || !CanWalk()){manual=false;Motion.Reset();stepper.Stop();return;}
            var r=Desktop.Rect(Handle);
            int steps=manual?76:45;
            double f=(++frames)/(double)steps;
            int facing=target.X>startAt.X?1:-1;
            if(manual && f>.5)facing=-facing;
            Motion.Pose(manual?(f<=.5?f*2:f*2-1):f,facing);
            int dx=(int)Math.Round((target.X-startAt.X)*(.5-.5*Math.Cos((manual?2:1)*Math.PI*f)));
            int dy=0;
            var xy=new Point(startAt.X+dx,startAt.Y+dy);
            Desktop.Move(Handle,Desktop.Constrain(xy,r.Size,Forms.Screen.FromHandle(Handle).WorkingArea));
            if(frames>=steps){manual=false;Motion.Reset();stepper.Stop();}
        }
    }
}
