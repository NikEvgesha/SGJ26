using UnityEngine;
using UnityEngine.UI;

namespace LittlePlanet.UI
{
    // All coordinates are in canvas units relative to the centre of the glyph.
    // The soft fringe on the strokes keeps the hairlines readable below 1080p.
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed partial class EclipseGlyph : MaskableGraphic
    {
        internal enum Shape { Star, Observatory, Rise, Cog, Heat, Moss, Grass, Horizon, Glow, Fade, Close, Ring, Glint, Dot,
            Snowflake, Thermometer, Wind, Sprout, Science, Flame, Seedling, Crew, Drop, Pointer, Wrench, Rocket,
            Wordmark, Eclipse, UpperOrbit, MenuStar }
        internal const float RestAngle = 2.12f;
        internal const float RingRadius = 90f;
        internal Shape shape;
        private VertexHelper mesh;
        private float fringe;
        private const float Tau = Mathf.PI * 2;

        private void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float aa, float ab, float ac, float ad)
        {
            int n = mesh.currentVertCount;
            mesh.AddVert(a, Tint(aa), Vector2.zero);
            mesh.AddVert(b, Tint(ab), Vector2.zero);
            mesh.AddVert(c, Tint(ac), Vector2.zero);
            mesh.AddVert(d, Tint(ad), Vector2.zero);
            mesh.AddTriangle(n,n+1,n+2);
            mesh.AddTriangle(n,n+2,n+3);
        }

        private Color ink;
        private Color Tint(float a) => new(ink.r, ink.g, ink.b, ink.a*a);

        private void Line(Vector2 a, Vector2 b, float width = 1.65f, float opacity = 1)
        {
            var n = Vector2.Perpendicular((b-a).normalized);
            var u = n * Mathf.Max(0.18f,(width-fringe)*0.5f);
            var v = u + n * fringe;
            Quad(a-u,b-u,b+u,a+u,opacity,opacity,opacity,opacity);
            Quad(a+u,b+u,b+v,a+v,opacity,opacity,0,0);
            Quad(a-v,b-v,b-u,a-u,0,0,opacity,opacity);
        }

        private static Vector2 Dir(float angle) => new(Mathf.Cos(angle), Mathf.Sin(angle));

        private void Arc(Vector2 center, float radius, float from=0, float to=Tau, float width=1.5f, float opacity=1)
        {
            int count = Mathf.Max(12, Mathf.CeilToInt((to-from)*Mathf.Sqrt(radius)*2.8f));
            var prev = Dir(from);
            float inner = Mathf.Max(0.14f,(width-fringe)*0.5f);
            float outer = inner + fringe;
            for (int i=1; i<=count; i++)
            {
                var next = Dir(Mathf.Lerp(from,to,(float)i/count));
                var a = center + prev*(radius-inner);
                var b = center + next*(radius-inner);
                var c = center + next*(radius+inner);
                var d = center + prev*(radius+inner);
                Quad(a,b,c,d,opacity,opacity,opacity,opacity);
                Quad(a,b,center+next*(radius-outer),center+prev*(radius-outer),opacity,opacity,0,0);
                Quad(d,c,center+next*(radius+outer),center+prev*(radius+outer),opacity,opacity,0,0);
                prev=next;
            }
        }

        private void Curve(Vector2 a, Vector2 b, Vector2 c, float width=1.65f)
        {
            Vector2 prev=a;
            for (int i=1; i<=18; i++)
            {
                float t=i/18f;
                var next=Vector2.Lerp(Vector2.Lerp(a,b,t),Vector2.Lerp(b,c,t),t);
                Line(prev,next,width);
                prev=next;
            }
        }

        private void Halo(Vector2 p, float rx, float ry, float strength)
        {
            for (int i=0; i<28; i++)
            {
                var a=Dir(i*Tau/28);
                var b=Dir((i+1)*Tau/28);
                a=new Vector2(a.x*rx,a.y*ry);
                b=new Vector2(b.x*rx,b.y*ry);
                Quad(p,p+a*.12f,p+b*.12f,p,strength,strength*.52f,strength*.52f,strength);
                Quad(p+a*.12f,p+a*.32f,p+b*.32f,p+b*.12f,strength*.52f,strength*.14f,strength*.14f,strength*.52f);
                Quad(p+a*.32f,p+a*.62f,p+b*.62f,p+b*.32f,strength*.14f,strength*.025f,strength*.025f,strength*.14f);
                Quad(p+a*.62f,p+a,p+b,p+b*.62f,strength*.025f,0,0,strength*.025f);
            }
        }

        private void Spark(Vector2 center, float r)
        {
            Halo(center,r*1.4f,r*1.4f,0.24f);
            for (int j=0; j<4; j++)
            {
                var x=Dir(j*Tau/4)*r;
                var y=Vector2.Perpendicular(x);
                var prev=center+x;
                for (int i=1; i<=12; i++)
                {
                    float t=i/12f;
                    var point=center+x*Mathf.Pow(1-t,3)+y*Mathf.Pow(t,3);
                    Quad(center,prev,point,center,1,1,1,1);
                    prev=point;
                }
            }
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            mesh=vh;
            vh.Clear();
            ink=color;
            fringe=Mathf.Clamp(0.96f / canvas.scaleFactor,0.65f,1.35f);
            var o=Vector2.zero;
            switch(shape)
            {
                case Shape.Wordmark: Wordmark(); break;
                case Shape.Eclipse: Eclipse(); break;
                case Shape.UpperOrbit: UpperOrbit(); break;
                case Shape.MenuStar: MenuStar(); break;
                case Shape.Drop:
                    Curve(new(0,23),new(-15,3),new(-15,-6),3.4f);
                    Curve(new(0,23),new(15,3),new(15,-6),3.4f);
                    Arc(new(0,-6),15,Mathf.PI,Tau,3.4f);
                    Arc(new(0,-6),8,Mathf.PI,4.52f,3);
                    break;
                case Shape.Pointer:
                    Line(new(-10,-5),new(0,5),4);
                    Line(new(0,5),new(10,-5),4);
                    break;
                case Shape.Flame:
                    Curve(new(-3,23),new(-2,14),new(-12,4),3);
                    Curve(new(-12,4),new(-23,-12),new(-5,-21),3);
                    Curve(new(-5,-21),new(9,-25),new(15,-12),3);
                    Curve(new(15,-12),new(19,-4),new(12,9),3);
                    Curve(new(12,9),new(12,4),new(7,1),3);
                    Curve(new(7,1),new(9,14),new(-3,23),3);
                    Curve(new(-4,-21),new(-11,-15),new(0,-3),2.6f);
                    Curve(new(0,-3),new(12,-15),new(4,-21),2.6f);
                    break;
                case Shape.Seedling:
                    Curve(new(-17,-20),new(0,-13),new(17,-20),3);
                    Curve(new(0,-17),new(-2,3),new(11,11),3);
                    Curve(new(3,3),new(1,20),new(22,20),3);
                    Curve(new(22,20),new(22,0),new(3,3),3);
                    Curve(new(0,-7),new(-19,-10),new(-22,10),3);
                    Curve(new(-22,10),new(-3,11),new(0,-7),3);
                    Line(new(-12,2),new(0,-7),2.5f);
                    break;
                case Shape.Wrench:
                    Curve(new(8,24),new(-6,21),new(-2,7),3);
                    Line(new(-2,7),new(-22,-13),3);
                    Curve(new(-22,-13),new(-27,-24),new(-15,-23),3);
                    Line(new(-15,-23),new(6,-2),3);
                    Curve(new(6,-2),new(21,-7),new(24,8),3);
                    Line(new(24,8),new(14,3),3);
                    Line(new(14,3),new(5,12),3);
                    Line(new(5,12),new(8,24),3);
                    Arc(new(-17,-17),2,width:2.5f);
                    break;
                case Shape.Rocket:
                    Curve(new(-15,-2),new(-3,23),new(23,23),3);
                    Curve(new(23,23),new(23,-3),new(-2,-15),3);
                    Line(new(-15,-2),new(-2,-15),3);
                    Arc(new(8,8),5,width:3);
                    Curve(new(-9,8),new(-21,9),new(-25,-5),3);
                    Line(new(-25,-5),new(-14,-3),3);
                    Curve(new(8,-9),new(9,-21),new(-5,-25),3);
                    Line(new(-5,-25),new(-3,-14),3);
                    Line(new(-13,-13),new(-22,-22),3);
                    break;
                case Shape.Crew:
                    Arc(new(0,8),8,width:3);
                    Arc(new(0,-18),13,0,Mathf.PI,3);
                    Line(new(-13,-18),new(13,-18),3);
                    for (int side=-1;side<=1;side+=2)
                    {
                        Arc(new(side*18,5),5,width:2.6f);
                        Curve(new(side*16,-5),new(side*27,-5),new(side*27,-15),2.6f);
                        Line(new(side*27,-15),new(side*18,-15),2.6f);
                    }
                    break;
                case Shape.Snowflake:
                    for (int i=0;i<6;i++)
                    {
                        var dir=Dir(i*Tau/6+Mathf.PI/2);
                        var cross=Vector2.Perpendicular(dir)*8;
                        Line(o,dir*29,4);
                        Line(dir*13,dir*21+cross,4);
                        Line(dir*13,dir*21-cross,4);
                    }
                    break;
                case Shape.Thermometer:
                    Arc(new(-4,-15),11,2.25f,Tau+.89f,4);
                    Arc(new(-4,19),7,0,Mathf.PI,4);
                    Line(new(-11,-7),new(-11,19),4);
                    Line(new(3,-7),new(3,19),4);
                    Line(new(-4,-17),new(-4,7),4);
                    for(int i=0;i<3;i++) Line(new(10,18-9*i),new(19,18-9*i),4);
                    break;
                case Shape.Wind:
                    Line(new(-22,10),new(3,10),4);
                    Arc(new(3,18),8,-Mathf.PI/2,Mathf.PI,4);
                    Line(new(-28,0),new(20,0),4);
                    Arc(new(20,7),7,-Mathf.PI/2,Mathf.PI/2,4);
                    Line(new(-16,-10),new(11,-10),4);
                    Arc(new(11,-18),8,-Mathf.PI,Mathf.PI/2,4);
                    break;
                case Shape.Sprout:
                    Line(new(0,-24),new(0,0),4);
                    Arc(new(1,23),23,-Mathf.PI/2,0,4);
                    Arc(new(24,0),23,Mathf.PI/2,Mathf.PI,4);
                    Arc(new(-24,-9),24,0,Mathf.PI/2,4);
                    Arc(new(0,15),24,Mathf.PI,Mathf.PI*1.5f,4);
                    Line(new(-14,-24),new(14,-24),4);
                    break;
                case Shape.Science:
                    Arc(o,24,0,Tau,1.35f,.4f);
                    for (int i=0;i<4;i++)
                    {
                        var ray=Dir(i*Tau/4);
                        Line(ray*11,ray*34,1.1f,.44f);
                    }
                    Spark(o,26);
                    var satellite=Dir(.94f)*24;
                    Halo(satellite,7,7,.66f);
                    for (int i=0;i<16;i++)
                        Quad(satellite,satellite+Dir(i*Tau/16)*2.65f,
                            satellite+Dir((i+1)*Tau/16)*2.65f,satellite,1,1,1,1);
                    break;
                case Shape.Star:
                    Arc(o,24,0,Tau,0.7f,0.48f);
                    Spark(o,34);
                    Spark(new(16,18),4);
                    break;
                case Shape.Observatory:
                    Line(new(-24,-17),new(24,-17));
                    Line(new(-18,-16),new(-18,-5));
                    Line(new(18,-16),new(18,-5));
                    Line(new(-20,-5),new(20,-5));
                    Arc(new(0,-5),18,0,0.69f);
                    Arc(new(0,-5),18,1.14f,Mathf.PI);
                    Line(new(4,2),new(15,18),2.1f);
                    Line(new(9,0),new(20,15),2.1f);
                    Line(new(13,20),new(22,14),2.2f);
                    Line(new(-6,-17),new(-6,-9));
                    Spark(new(-17,15),7);
                    break;
                case Shape.Rise:
                    Curve(new(-23,-17),new(0,-6),new(23,-17));
                    Line(new(-12,-5),new(0,3));
                    Line(new(0,3),new(12,-5));
                    Spark(new(0,14),13);
                    Line(new(-15,8),new(-19,12),1.2f);
                    Line(new(15,8),new(19,12),1.2f);
                    break;
                case Shape.Cog:
                    Arc(o,6.5f);
                    for(int i=0; i<8; i++)
                    {
                        float a=i*Tau/8;
                        Line(Dir(a-0.23f)*15,Dir(a-0.13f)*19);
                        Line(Dir(a-0.13f)*19,Dir(a+0.13f)*19);
                        Line(Dir(a+0.13f)*19,Dir(a+0.23f)*15);
                        Line(Dir(a+0.23f)*15,Dir(a+Tau/8-0.23f)*15);
                    }
                    break;
                case Shape.Heat:
                    for (int i=-1; i<=1; i++)
                    {
                        float x=i*13;
                        Curve(new(x-2,-19),new(x+5,-10),new(x,0));
                        Curve(new(x,0),new(x-5,10),new(x+2,19));
                    }
                    break;
                case Shape.Moss:
                    Curve(new(0,-26),new(-3,-8),new(0,21));
                    Curve(new(-1,-18),new(3,-7),new(16,-3));
                    Curve(new(-1,-9),new(-7,1),new(-17,4));
                    Curve(new(-1,5),new(3,10),new(12,14));
                    Curve(new(0,13),new(-6,18),new(-9,21));
                    Arc(new(0,24),2.6f);
                    Arc(new(19,-2),3.1f);
                    Arc(new(-20,5),3.1f);
                    Arc(new(15,16),2.7f);
                    Arc(new(-11,23),2.2f);
                    break;
                case Shape.Grass:
                    Curve(new(-7,-20),new(-10,1),new(-22,12));
                    Curve(new(-2,-20),new(-7,6),new(-2,17));
                    Curve(new(3,-20),new(7,8),new(22,20));
                    Curve(new(9,-20),new(12,-4),new(18,0));
                    break;
                case Shape.Horizon:
                    float half=rectTransform.rect.width/2;
                    for (int i=-1; i<=1; i+=2)
                    {
                        float len=half*i, h=0.75f;
                        Quad(new(0,-h),new(len,-h),new(len,h),new(0,h),1,0,0,1);
                        Quad(new(0,0),new(len,0),new(len,5),new(0,5),0.17f,0,0,0);
                        Quad(new(0,0),new(len,0),new(len,-5),new(0,-5),0.17f,0,0,0);
                    }
                    break;
                case Shape.Glow:
                    Halo(o,335,88,0.18f);
                    Halo(o,104,10,0.55f);
                    Halo(o,105,66,0.25f);
                    Halo(o,32,5,0.92f);
                    break;
                case Shape.Ring:
                    Arc(o,rectTransform.rect.width/2,0,Mathf.PI,1.2f);
                    break;
                case Shape.Glint:
                    var p=Dir(RestAngle)*RingRadius;
                    Halo(p,42,42,0.68f);
                    Spark(p,17);
                    Arc(o,RingRadius,RestAngle-.2f,RestAngle+.2f,2.1f);
                    break;
                case Shape.Fade:
                    var r=rectTransform.rect;
                    Quad(r.min,new(r.xMax,r.yMin),r.max,new(r.xMin,r.yMax),1,1,0,0);
                    break;
                case Shape.Close:
                    Line(new(-9,-9),new(9,9));
                    Line(new(9,-9),new(-9,9));
                    break;
                case Shape.Dot:
                    Halo(o,17,17,0.55f);
                    Arc(o,3,0,Tau,6);
                    break;
            }
        }
    }
}
