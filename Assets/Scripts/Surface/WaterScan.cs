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
                        var point=Closest(origin,wet.Slice(0,count),Vector3.Cross(b-a,c-a).normalized);
                        float d=(origin-point).sqrMagnitude;
                        if (d>best) continue;
                        found=true;
                        best=d;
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

        private static Vector3 Closest(Vector3 origin,Span<Vector3> polygon,Vector3 normal)
        {
            var a=polygon[polygon.Length-1];
            var projection=origin-normal*Vector3.Dot(origin-a,normal);
            bool inside=true;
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
    }
}
