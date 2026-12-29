using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    // Metres, in the same deck frame as ArtSource/Ship/build.py. The two
    // stools are also the checkers players' anchors, in board order.
    internal static class StationSeats
    {
        internal const float Deck=1.08f;
        internal const float Back=1.105f, Arm=.77f, Bench=.50f, Stool=.475f;
        internal readonly struct Couch
        {
            internal readonly float X,Z,Half;
            internal readonly int Places;
            internal Couch(float x,float z,float width,int places)
            {
                X=x; Z=z; Half=width*.5f; Places=places;
            }
        }

        private static readonly Couch[] couches={
            new(3.45f,12.511f,3.045f,3),new(-4.45f,9.74f,1.418f,1),
            new(-15.6f,9.854f,2.481f,2),new(-12.85f,9.854f,2.481f,2),new(-10.1f,9.854f,2.481f,2)
        };
        internal readonly struct Place
        {
            internal readonly Vector3 Base;
            internal readonly float Yaw;
            internal readonly string Name;
            internal Place(float x,float z,float yaw,string name)
            {
                Base=new Vector3(x,Deck,z);
                Yaw=yaw;
                Name=name;
            }
        }

        internal static readonly Place[] All=Layout();
        private static Place[] Layout()
        {
            var seats=new System.Collections.Generic.List<Place>{
                new(3.85f,7.90f,0,"пуфик"),new(3.85f,10.10f,180,"пуфик")
            };
            foreach (var c in couches)
            for (int i=0;i<c.Places;i++)
            {
                float offset=(i-(c.Places-1)*.5f)*(c.Places==2?1.07f:.735f);
                seats.Add(new Place(c.X+offset,c.Z-.353f,180,c.Places==1?"кресло":"диван"));
            }
            return seats.ToArray();
        }

        // Foot support is separate from non-climbable tables and the walls.
        internal static float Height(Vector3 p)
        {
            if (p.z<7.5f || p.z>13.3f) return 0;
            if (Mathf.Abs(p.x-3.85f)<.55f && Mathf.Abs(Mathf.Abs(p.z-9)-1.1f)<.39f) return Stool;
            foreach (var c in couches)
            {
                float edge=Mathf.Abs(p.x-c.X)-c.Half, z=p.z-c.Z;
                if (edge>.17f || z<-.65f || z>.692f) continue;
                if (z>.068f) return Back;
                return edge>-.224f ? Arm : Bench;
            }
            return 0;
        }

        internal static bool TableBlocks(Vector3 p)
        {
            if (Mathf.Abs(p.x-3.85f)<.92f && Mathf.Abs(p.z-9)<.86f) return true;
            if (p.x> -8) return false;
            // Round tables leave a landing at either end of the dinette.
            for (int i=2;i<couches.Length;i++)
            {
                float x=p.x-couches[i].X,z=p.z-8.45f;
                if (x*x+z*z<.96f*.96f) return true;
            }
            return false;
        }

        internal static bool InReach(Vector3 eye,int id)
        {
            if ((uint)id>=All.Length) return false;
            var v=eye-All[id].Base;
            return (v.x*v.x+v.z*v.z)<(id<2?1.18f*1.18f:1.55f*1.55f) && v.y>=1 && v.y<2.8f;
        }

        internal static int LookAt(Vector3 eye,Vector3 look)
        {
            float best=float.MaxValue;
            int found=-1;
            for (int i=0;i<All.Length;i++)
            {
                if (!InReach(eye,i)) continue;
                var v=All[i].Base-eye;
                v.y=0;
                float d=v.magnitude;
                float along=Vector3.Dot(look,v);
                if (d>.38f && along<.47f*d && !(look.y<-.78f && d<.72f)) continue;
                if (i<2 && d>.38f && look.y>-.46f) continue;
                float cost=d*1.45f-along;
                if (cost<best) { best=cost; found=i; }
            }
            return found;
        }
    }
}
