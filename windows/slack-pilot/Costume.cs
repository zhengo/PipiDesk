using System.Windows.Controls;
using System.Windows.Media;
namespace DotDesk.Pilot
{
    internal static class Costume
    {
        static void AddShape(Canvas c,string fill,string path)
        {
            c.Children.Add(new System.Windows.Shapes.Path{Data=Geometry.Parse(path),Fill=(Brush)new BrushConverter().ConvertFromString(fill)});
        }
        internal static Canvas Create(int id)
        {
            var c=new Canvas{Width=100,Height=92};
            if(id==2){
                AddShape(c,"#A46509","M37,5 L46,10 50,1 55,10 64,5 61,18 40,18Z");
                AddShape(c,"#FFDC68","M39,7 L46,12 50,3 55,12 62,7 60,16 41,16Z");
                AddShape(c,"#D04534","M50,9l3,3 -3,3 -3,-3Z");
            }
            if(id==3){
                AddShape(c,"#972C27","M63,69L85,85 74,90 58,73Z");
                AddShape(c,"#D74336","M16,63Q46,72 84,63L84,72 Q49,82 16,72Z");
                AddShape(c,"#FFE7AC","M25,66l4,0 1,9 -4,-1Z M33,67l4,0 1,9 -4,-1Z");
            }
            if(id==4){
                AddShape(c,"#25755B","M27,18 Q48,-15 72,18Q49,15 27,18Z");
                AddShape(c,"#94CB68","M31,16 Q48,-9 65,14 L44,10Z");
            }
            if(id==5){
                AddShape(c,"#DDB29F","M43,20C15,-3 44,-9 48,16Z M55,17C59,-11 86,1 59,21Z");
                AddShape(c,"#FFF4EA","M44,19C18,-1 43,-8 47,16Z M56,17C60,-8 83,1 59,20Z");
                AddShape(c,"#F4B4B5","M44,16Q29,-4 40,7Z M59,17Q70,-4 66,7Z");
            }
            if(id==6){
                AddShape(c,"#D73B30","M31,19Q43,-12 73,10L73,14 60,9 68,19Z");
                AddShape(c,"#FBEAD1","M30,17Q48,11 68,17L68,22Q47,17 30,22Z M69,12a4,4 0 1,0 8,0a4,4 0 1,0 -8,0");
            }
            if(id==7)AddShape(c,"#DE6847","M68,8L71,15 78,16 73,21 74,28 68,24 61,27 63,20 58,15 65,15Z");
            return c;
        }

    }
}
