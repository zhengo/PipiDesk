using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Diagnostics;
using System.IO;
using System.Windows.Threading;
using Forms=System.Windows.Forms;
using System.Text;

namespace DotDesk.Pilot
{
    internal sealed partial class Habits
    {
        public int Motion=1;
        public bool Follow=true;
        public string Name="小皮";
        internal static Habits Parse(byte[] data)
        {
            var h=FlatSettings.Decode<Habits>(Encoding.UTF8.GetString(data));
            return h!=null && h.Valid()?h:new Habits();
        }
        internal bool Valid()
        {
            return Costume>=0 && Costume<Outfits.Length && RemindersValid() && DayValid() && Motion>=0 && Motion<=2 && !String.IsNullOrWhiteSpace(Name) && Name.Length<=12 && !Array.Exists(Name.ToCharArray(),char.IsControl);
        }
        internal byte[] Bytes(){return FlatSettings.Encode(this);}
        internal Habits Clone(){return (Habits)MemberwiseClone();}
    }

    internal sealed class Movement : IDisposable
    {
        readonly Companion pet;
        readonly DispatcherTimer timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(42)};
        readonly Stopwatch clock=Stopwatch.StartNew();
        readonly Bitmap[] frames=new Bitmap[8];
        readonly float w,h,ex,ey;
        int ticks,strokes,dress=1,side;
        double last,walk,angle,px,py,open;
        long breath=-9999,wave=-9999,land=-9999,heart=-9999,touched=-9999,react=-9999,previous;
        string symbol="";
        bool pulling;
        internal bool Sleeping,Watching;
        internal bool Enabled{get{return pet.Routine.Motion!=0 && Forms.SystemInformation.IsMenuAnimationEnabled && pet.IsVisible;}}
        internal Movement(Companion owner)
        {
            pet=owner;
            using(var resource=typeof(Movement).Assembly.GetManifestResourceStream("layers"))
            using(var reader=new BinaryReader(resource)){
                w=reader.ReadSingle();h=reader.ReadSingle();ex=reader.ReadSingle();ey=reader.ReadSingle();
                for(int i=0;i<frames.Length;i++){
                    int length=reader.ReadInt32();
                    if(i>1){resource.Position+=length;continue;}
                    frames[i]=Read(reader,length);
                }
            }
            timer.Tick+=delegate {Draw();};
        }
        static Bitmap Read(BinaryReader reader,int length){
            using(var data=new MemoryStream(reader.ReadBytes(length)))
            using(var raw=Image.FromStream(data)){
                var result=new Bitmap(raw.Width,raw.Height,PixelFormat.Format32bppPArgb);
                using(var g=Graphics.FromImage(result))g.DrawImage(raw,new Rectangle(0,0,result.Width,result.Height),0,0,raw.Width,raw.Height,GraphicsUnit.Pixel);
                return result;
            }
        }
        internal void Dress(int id){
            if(id==dress)return;
            if(dress>1){frames[dress].Dispose();frames[dress]=null;}
            dress=id;
            if(id>1)using(var resource=typeof(Movement).Assembly.GetManifestResourceStream("layers"))
            using(var r=new BinaryReader(resource)){
                resource.Position=16;
                for(int i=0;i<id;i++){int n=r.ReadInt32();resource.Position+=n;}
                frames[id]=Read(r,r.ReadInt32());
            }
            Draw();
        }
        internal void Rest(bool sleep){Sleeping=sleep;Watching=false;open=0;Draw();}
        internal void Tick(){
            if(!Enabled || pet.UsingMenu || Watching || pet.Quiet())return;
            if(++ticks%(Sleeping?9:pet.Routine.Motion==1?4:2)!=0)return;
            breath=clock.ElapsedMilliseconds;
            if(!Sleeping && ticks%12==0)wave=breath;
            Draw();
        }
        internal void Leave(){if(Watching){Watching=false;previous=clock.ElapsedMilliseconds;timer.Start();}}
        internal void Move(double x,double y){
            if(Sleeping || !Enabled)return;
            var now=clock.ElapsedMilliseconds;
            if(pet.Routine.Follow){
                if(!Watching)previous=now;
                Watching=true;px=Math.Max(-1,Math.Min(1,x));py=Math.Max(-1,Math.Min(1,y));timer.Start();
            }
            if(y>-.05 || Math.Abs(x-last)<.13)return;
            if(now-touched>650)strokes=0;
            last=x;touched=now;
            if(++strokes>=5 && now-heart>=3000){strokes=0;heart=now;pet.Earn(false);Reaction("♥");}
        }
        internal void Wave(){if(!Sleeping && Enabled){wave=clock.ElapsedMilliseconds;timer.Start();}}
        internal void Reaction(string icon){
            if(!Enabled || Sleeping)return;
            symbol=icon;react=clock.ElapsedMilliseconds;Draw();
        }
        internal void Pull(int dx){if(Enabled && !Sleeping){pulling=true;angle=Math.Max(-11,Math.Min(11,-dx*.18));Draw();}}
        internal void Land(){pulling=false;land=clock.ElapsedMilliseconds;Draw();}
        internal void Pose(double t,int dir){walk=t;side=dir;Draw();}
        internal void Reset(){if(walk!=0){walk=0;Draw();}}
        static double Pulse(long ms,double span){return ms>=span?0:Math.Sin(Math.PI*ms/span);}
        internal void Draw(){
            if(pet.Handle==IntPtr.Zero || pet.Ended){timer.Stop();return;}
            long now=clock.ElapsedMilliseconds;
            double elapsed=now-previous;previous=now;
            open=Watching?Math.Min(1,open+elapsed/210):Math.Max(0,open-elapsed/310);
            double lift=Math.Min(1,Math.Min(walk,1-walk)*7),phase=6*Math.PI*walk;
            double stride=Math.Sin(phase);
            double bob=Pulse(now-breath,1350)*.024;
            double bounce=(now-land)<590?Math.Sin((now-land)*Math.PI/190)*Math.Exp(-(now-land)/200.0):0;
            double tilt=Sleeping?-8:pulling?angle:-3*Pulse(now-wave,510)+angle*bounce-5*Pulse(now-react,600);
            double height=(Sleeping?.79:pulling?1.044:1)+bob-bounce*.23;
            var g=pet.Begin(pet.Width,pet.Height);
            g.ScaleTransform(pet.Width/100f,pet.Height/92f);
            if(lift>0 && !Sleeping){
                // The hip lies inside the silhouette, even during a bounce.
                // Two short links meet at a flexing knee. Only the swing foot lifts.
                double direction=side;
                double ease=lift*lift*(3-2*lift);
                for(int i=0;i<2;i++){
                    double sign=i==0?1:-1;
                    double swing=Math.Max(0,Math.Cos(phase)*sign);
                    float hipX=(float)((i==0?30:68)+direction*1.4*stride);
                    float hipY=60;
                    float ankleX=(float)(hipX+direction*sign*5.1*stride*ease);
                    float ankleY=(float)(61+ease*(23.2-6.3*swing));
                    float kneeX=(float)((hipX+ankleX)*.5+direction*(2.2+4.5*swing)*ease);
                    float kneeY=(float)(hipY*.35+ankleY*.65);
                    float bend=2.6f;
                    using(var limb=new Pen(Color.FromArgb(55,45,35),3.4f))
                    using(var path=new GraphicsPath()){
                        limb.StartCap=limb.EndCap=LineCap.Round;
                        limb.LineJoin=LineJoin.Round;
                        path.AddBezier(hipX,hipY,hipX,hipY+3,kneeX,kneeY-bend,kneeX,kneeY);
                        path.AddBezier(kneeX,kneeY,kneeX,kneeY+bend,ankleX,ankleY-2,ankleX,ankleY);
                        g.DrawPath(limb,path);
                    }
                    var foot=g.Save();
                    g.TranslateTransform(ankleX,ankleY);
                    g.ScaleTransform(side,1);
                    g.RotateTransform((float)(-sign*stride*15*ease));
                    using(var shoe=new GraphicsPath())
                    using(var fill=new SolidBrush(Color.FromArgb(38,34,32))){
                        shoe.AddBezier(-3.5f,1,-4,-3,1,-3.3f,4,-1.6f);
                        shoe.AddBezier(4,-1.6f,7.8f,.5f,7,3.3f,4.8f,3.6f);
                        shoe.AddLine(4.8f,3.6f,-1,3.6f);
                        shoe.AddBezier(-1,3.6f,-3,3.5f,-3.5f,2.6f,-3.5f,1);
                        g.FillPath(fill,shoe);
                    }
                    g.Restore(foot);
                }
            }
            var state=g.Save();
            g.TranslateTransform(50,(float)(80-lift*(2.8+1.1*Math.Abs(stride))-3*Pulse(now-react,600)*(1-lift)));
            g.RotateTransform((float)tilt);
            g.ScaleTransform((float)((pulling?.92:1)+bounce*.08),(float)height);
            g.TranslateTransform(-50,-80);
            float s=Math.Min(94f/w,(float)(85-8*lift)/h);
            float x0=(100-w*s)/2,y0=(float)(5+(85-8*lift-h*s)/2);
            g.DrawImage(frames[open>0?1:0],x0,y0,w*s,h*s);
            if(open>0){
                float f=(float)(open*open*(3-2*open));
                for(int i=0;i<2;i++){
                    float x=x0+(ex+i*40+(float)px*4*f)*s;
                    float y=y0+(ey+i*2.8f+(float)py*3*f)*s;
                    using(var pen=new Pen(Color.FromArgb(33,30,30),3*s)){
                        pen.StartCap=pen.EndCap=LineCap.Round;
                        if(f<.55f){float extent=7*s*(1-f);g.DrawBezier(pen,x-extent,y,x-extent*.4f,y+extent*.8f,x+extent*.4f,y+extent*.8f,x+extent,y);}
                        if(f>.15f)g.FillEllipse(Brushes.Black,x-4.6f*s,y-7*s*f,9.2f*s,14*s*f);
                    }
                }
            }
            if(dress>1)g.DrawImage(frames[dress],3,5,94,(int)(85-8*lift));
            g.Restore(state);
            if(Sleeping || now-react<1800){
                using(var font=new Font("Segoe UI Symbol",14,FontStyle.Bold,GraphicsUnit.Pixel))
                using(var color=new SolidBrush(Sleeping?Color.SlateBlue:Color.FromArgb((int)(205*Math.Min(1,(1800-(now-react))/600.0)),186,68,59)))
                    g.DrawString(Sleeping?"zZ":symbol,font,color,78,0);
            }
            if(pet.Marked){g.FillEllipse(Brushes.White,79,6,14,14);g.FillEllipse(Brushes.OrangeRed,81,8,10,10);}
            pet.Present();
            bool animating=(Watching?open<1:open>0) || now-breath<1350 || now-wave<510 || now-land<590 || now-react<1800;
            if(!animating || !pet.IsVisible)timer.Stop();
            else {
                var speed=TimeSpan.FromMilliseconds(now-breath<1350 && !Watching && now-wave>=510 && now-react>=1800?85:42);
                if(timer.Interval!=speed)timer.Interval=speed;
                timer.Start();
            }
        }
        public void Dispose(){timer.Stop();foreach(var image in frames)if(image!=null)image.Dispose();}
    }
}
