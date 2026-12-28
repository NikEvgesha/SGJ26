using System;
using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    internal sealed partial class PlanetIce
    {
        // Use the same triangle fans as the ocean. A shoreline can cross a triangle
        // inside the scan radius even when all of its vertices lie outside it.
        internal bool FindWater(Vector3 origin,float radius,out Vector3 target)
        {
            target=default;
            float sea=planet.CurrentWaterRadius;
            if (Volume==null || sea<=0 || radius<=0) return false;
            float best=radius*radius;
            bool found=false;
            Span<Vector3> wet=stackalloc Vector3[4];
            int start=0;
            foreach (var tile in planet.Tiles)
            {
                int end=start+3*tile.Corners.Count;
                if (Volume.TileDistanceSquared(tile.Index,origin)<=best)
                {
                    for (int i=start;i<end;i+=3)
                    {
                        Vector3 a=surface[triangles[i]], b=surface[triangles[i+1]], c=surface[triangles[i+2]];
                        float ar=sea/a.magnitude, br=sea/b.magnitude, cr=sea/c.magnitude;
                        if (ar<=1 && br<=1 && cr<=1) continue;
                        a*=ar;
                        b*=br;
                        c*=cr;
                        // Clip the sea triangle against the plane of the bed.
                        int count=0;
                        ClipEdge(a,b,ar-1,br-1,wet,ref count);
                        ClipEdge(b,c,br-1,cr-1,wet,ref count);
                        ClipEdge(c,a,cr-1,ar-1,wet,ref count);
                        if (!ReachableWater(origin,wet.Slice(0,count),Vector3.Cross(b-a,c-a).normalized,
                                Volume.OpenWorld ? 1 : latitudeLimit,best,out var point)) continue;
                        found=true;
                        best=(origin-point).sqrMagnitude;
                        target=point;
                    }
                }
                start=end;
            }
            return found;
        }

        private static void ClipEdge(Vector3 a,Vector3 b,float da,float db,Span<Vector3> wet,ref int count)
        {
            if (da>=0) wet[count++]=a;
            if (da*db<0) wet[count++]=Vector3.LerpUnclamped(a,b,da/(da-db));
        }

        // A scan may cross the edge of the melt belt. Checking the tile centre
        // or rejecting the nearest point alone would lose an accessible shore.
        private static bool ReachableWater(Vector3 origin,Span<Vector3> wet,Vector3 normal,
            float limit,float best,out Vector3 target)
        {
            target=Closest(origin,wet,normal);
            if ((target-origin).sqrMagnitude>best) return false;
            if (Mathf.Abs(target.normalized.y)<=limit) return true;

            // The boundary |y| = sin(latitude) * |p| is a cone. At each
            // candidate longitude a tangent plane gives a safe linear cut.
            // Refine the longitude at the new nearest point. Start from each
            // usable side so a narrow sliver at either end is not discarded.
            var closest=target;
            float sign=Mathf.Sign(closest.y);
            float cosine=Mathf.Sqrt(Mathf.Max(0,1-limit*limit));
            Span<Vector3> half=stackalloc Vector3[5];
            Span<Vector3> belt=stackalloc Vector3[6];
            bool found=false;
            for (int i=-1;i<wet.Length;i++)
            {
                var probe=i<0 ? closest : wet[i];
                if (i>=0 && sign*probe.normalized.y>limit) continue;
                for (int pass=0;pass<4;pass++)
                {
                    var along=new Vector3(probe.x,0,probe.z).normalized*(limit-2e-7f);
                    int n=ClipPlane(wet,along+Vector3.up*cosine,half);
                    if (n==0) break;
                    n=ClipPlane(half.Slice(0,n),along-Vector3.up*cosine,belt);
                    if (n==0) break;
                    var point=Closest(origin,belt.Slice(0,n),normal);
                    float d=(point-origin).sqrMagnitude;
                    if (d<=best && Mathf.Abs(point.normalized.y)<=limit)
                    {
                        best=d;
                        target=point;
                        found=true;
                    }
                    if ((point-probe).sqrMagnitude<1e-8f) break;
                    probe=point;
                }
            }
            return found;
        }

        private static int ClipPlane(Span<Vector3> polygon,Vector3 plane,Span<Vector3> result)
        {
            var a=polygon[polygon.Length-1];
            float da=Vector3.Dot(a,plane);
            int count=0;
            foreach (var b in polygon)
            {
                float db=Vector3.Dot(b,plane);
                ClipEdge(a,b,da,db,result,ref count);
                a=b;
                da=db;
            }
            return count;
        }

        private static Vector3 Closest(Vector3 origin,Span<Vector3> polygon,Vector3 normal)
        {
            var a=polygon[polygon.Length-1];
            var projection=origin-normal*Vector3.Dot(origin-a,normal);
            bool inside=polygon.Length>=3;
            Vector3 nearest=a;
            float best=float.PositiveInfinity;
            foreach (var b in polygon)
            {
                var edge=b-a;
                if (Vector3.Dot(Vector3.Cross(edge,origin-a),normal)<0) inside=false;
                float t=Vector3.Dot(origin-a,edge)/Mathf.Max(edge.sqrMagnitude,1e-12f);
                var p=a+edge*Mathf.Clamp01(t);
                float d=(origin-p).sqrMagnitude;
                if (d<best) { best=d; nearest=p; }
                a=b;
            }
            return inside ? projection : nearest;
        }

#if UNITY_EDITOR
        [UnityEditor.MenuItem("Tools/Little Planet/Проверить берег сканера")]
        internal static void CheckWaterScanBelt()
        {
            float limit=Mathf.Sin(15*Mathf.Deg2Rad);
            float edge=100*Mathf.Tan(15*Mathf.Deg2Rad);
            foreach (int sign in new[]{-1,1})
            {
                var feet=new Vector3(0,sign*29,102);
                var pond=new Vector3[]{new(-2,sign*28,100),new(2,sign*28,100),new(0,sign*31,100)};
                var normal=Vector3.forward*sign;
                if (ReachableWater(feet,pond,normal,limit,144,out _))
                    throw new InvalidOperationException("Сканер ведёт за границу плавки");
                pond[0].y=pond[1].y=sign*25;
                if (ReachableWater(feet,pond,normal,limit,2.5f*2.5f,out _))
                    throw new InvalidOperationException("Доступный берег за пределами радиуса");
                if (!ReachableWater(feet,pond,normal,limit,9,out var point) ||
                    Mathf.Abs(point.normalized.y)>limit ||
                    Vector3.Distance(point,new Vector3(0,sign*edge,100))>.001f)
                    throw new InvalidOperationException("Потерян доступный край водоёма");
                feet.y=sign*26;
                if (!ReachableWater(feet,pond,normal,limit,4,out point) ||
                    (point-feet).sqrMagnitude>4)
                    throw new InvalidOperationException("Потеряна точка ровно на границе радиуса");
            }
            Debug.Log("Проверка берега сканера пройдена.");
        }
#endif
    }
}
