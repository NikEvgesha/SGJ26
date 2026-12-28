using UnityEngine;

namespace LittlePlanet.UI
{
    internal sealed partial class EclipseGlyph
    {
        private void MenuStar()
        {
            ink=new Color(.44f,.74f,1);
            Halo(Vector2.zero,54,54,.36f);
            Halo(Vector2.zero,43,6,.47f);
            ink=new Color(1,.95f,.81f);
            Flare(Vector2.zero,25);
            for (int i=0;i<4;i++)
            {
                var ray=Dir(Tau/8+i*Tau/4);
                Line(ray*6,ray*11,1.35f,.83f);
            }
            ink=Color.white;
            Arc(Vector2.zero,2.2f,width:4.4f);
        }

        private void Beam(float start,float end,float y,float strength=1)
        {
            Quad(new(start,y-.9f),new(end,y-.9f),new(end,y+.9f),new(start,y+.9f),
                strength,0,0,strength);
        }

        private void Eclipse()
        {
            ink=new Color(1,.39f,.08f);
            Halo(new(-22,25),76,68,.76f);
            Halo(new(-39,8),60,67,.56f);
            Halo(new(-38,0),124,10,.5f);
            ink=new Color(1,.81f,.42f);
            Beam(-42,-148,0);
            Beam(42,148,0);
            // Offset the near disc to taper the crescent at both ends.
            const int count=96;
            for (int layer=0;layer<2;layer++)
            {
                var center=layer==0 ? Vector2.zero : new Vector2(6,-4);
                ink=layer==0 ? new Color(1,.91f,.58f) : new Color(.009f,.012f,.032f);
                for (int j=0;j<count;j++)
                {
                    var a=Dir(j*Tau/count);
                    var b=Dir((j+1)*Tau/count);
                    Quad(center,center+a*42,center+b*42,center,1,1,1,1);
                    Quad(center+a*42,center+a*43,center+b*43,center+b*42,1,0,0,1);
                }
            }
            ink=new Color(1,.44f,.11f);
            Halo(new(-25,30),48,48,.26f);
        }

        private void Wordmark()
        {
            // Geometric capitals, including the open A in PLANET.
            void Stroke(float x,float y,float u,float v,float width=7) => Line(new(x,y),new(u,v),width);
            Stroke(-198,-27,-198,27);
            Stroke(-199,23.5f,-180,23.5f);
            Arc(new(-180,10),13.5f,-Mathf.PI/2,Mathf.PI/2,7);
            Stroke(-199,-3.5f,-180,-3.5f);
            Stroke(-131,-27,-131,27);
            Stroke(-131,-23.5f,-99,-23.5f);
            Stroke(-68,-26,-42,25);
            Stroke(-43,25,-17,-26);
            Stroke(-45,24,-40,24,6);
            Stroke(17,-27,17,27);
            Stroke(17,25,60,-25);
            Stroke(60,-27,60,27);
            Stroke(101,-27,101,27);
            Stroke(101,23.5f,131,23.5f);
            Stroke(101,0,128,0);
            Stroke(101,-23.5f,131,-23.5f);
            Stroke(160,23.5f,204,23.5f);
            Stroke(182,-27,182,24);
            void Small(float x,float y,float u,float v) => Stroke(x,y+63,u,v+63,3.2f);
            foreach (float x in new[]{-111,62})
            {
                Small(x,-11,x,11);
                Small(x,-9.4f,x+13,-9.4f);
            }
            Small(-66,-11,-66,11);
            foreach (float x in new[]{-24,20})
            {
                Small(x,-11,x,10);
                Small(x-9,9.4f,x+9,9.4f);
            }
            Small(104,-11,104,11);
            Small(104,9.4f,118,9.4f);
            Small(104,0,116,0);
            Small(104,-9.4f,118,-9.4f);
            Beam(-17,-212,-62);
            Beam(17,212,-62);
            ink=new Color(1,.76f,.27f);
            Flare(new(0,-62),13);
        }

        private void Flare(Vector2 center,float size)
        {
            Spark(center,size);
            for (int i=0;i<4;i++)
            {
                var axis=Dir(i*Tau/4);
                var side=Vector2.Perpendicular(axis)*1.25f;
                var tip=center+axis*size;
                Quad(center-side,tip,tip,center+side,1,.25f,.25f,1);
            }
        }

        private void UpperOrbit()
        {
            // Facets are projected only when the canvas geometry is rebuilt.
            var rock=PlanetSystem.IcosphereBuilder.Build(1,1);
            void Moon(Vector2 center,float w,float h,float angle)
            {
                Vector3 Point(int index)
                {
                    Vector3 p=rock.Vertices[rock.Triangles[index]];
                    return Quaternion.Euler(0,0,angle)*new Vector3(p.x*w,p.y*h,p.z*w);
                }
                for (int i=0;i<rock.Triangles.Count;i+=3)
                {
                    var a=Point(i);
                    var b=Point(i+1);
                    var c=Point(i+2);
                    var n=Vector3.Cross(b-a,c-a).normalized;
                    if (n.z>=0) continue;
                    float light=Vector3.Dot(n,new Vector3(-.72f,.68f,.13f));
                    ink=Color.Lerp(new Color(.07f,.13f,.23f),new Color(.44f,.56f,.71f),.42f+.5f*light);
                    ink=Color.Lerp(ink,new Color(1,.84f,.61f),Mathf.SmoothStep(0,1,(light-.25f)*1.8f));
                    Quad(center+(Vector2)a,center+(Vector2)b,center+(Vector2)c,center+(Vector2)a,1,1,1,1);
                }
            }
            ink=new Color(.94f,.65f,.4f,.09f);
            Curve(new(186,336),new(430,454),new(752,480),.6f);
            Moon(new(341,399),22,22,22);
            ink=new Color(1,.82f,.55f);
            Flare(new(-31,383),16);
            Flare(new(540,425),12);
            Flare(new(-49,-327),13);
            Flare(new(310,-415),9);
        }
    }
}
