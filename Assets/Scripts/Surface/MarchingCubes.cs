using System;
using System.Collections.Generic;
using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    // Cube corner bits are (u,v,radial). u cross v points away from the planet.
    // Build the 256 cases once. Every contour lies on the 12 cube edges, without
    // tetrahedral diagonals. On a saddle, link the two edges at each solid corner
    // so the adjacent cube makes exactly the same decision on the shared face.
    internal static class MarchingCubes
    {
        private static readonly int[] Start = { 0,2,4,6, 0,1,4,5, 0,1,2,3 };
        private static int End(int edge) => Start[edge] | (1 << (edge / 4));
        private static readonly int[][] Cases = MakeCases();

        private static int[][] MakeCases()
        {
            var cases = new int[256][];
            for (int mask=0; mask<256; mask++)
            {
                bool Solid(int corner) => (mask & (1<<corner))!=0;
                var next = new int[12];
                Array.Fill(next,-1);
                for (int axis=0;axis<3;axis++)
                for (int high=0;high<=1;high++)
                {
                    int o=high<<axis;
                    int u=1<<((axis+1)%3), v=1<<((axis+2)%3);
                    if (high==0) (u,v)=(v,u);
                    int[] corners={o,o|u,o|u|v,o|v};
                    for (int j=0;j<4;j++)
                    {
                        // Trace from air into the solid part of this outward-facing
                        // face and leave it at the next change of sign.
                        if (Solid(corners[j]) || !Solid(corners[(j+1)%4])) continue;
                        int k=(j+1)%4;
                        while (Solid(corners[(k+1)%4])) k=(k+1)%4;
                        int enter=Edge(corners[j],corners[(j+1)%4]);
                        int exit=Edge(corners[k],corners[(k+1)%4]);
                        next[enter]=exit;
                    }
                }
                var result=new List<int>();
                for (int e=0;e<12;e++)
                {
                    if (next[e]<0) continue;
                    int a=next[e];
                    next[e]=-1;
                    while (a!=e)
                    {
                        int b=next[a];
                        next[a]=-1;
                        if (b!=e) { result.Add(e); result.Add(a); result.Add(b); }
                        a=b;
                    }
                }
                cases[mask]=result.ToArray();
            }
            return cases;
        }

        private static int Edge(int a,int b)
        {
            for (int e=0;e<12;e++) if (Start[e]==(a&b) && End(e)==(a|b)) return e;
            throw new InvalidOperationException("Invalid cube edge");
        }

        // Reuse a single work buffer for all dirty chunks and weld intersections
        // by the sample at the beginning of each edge and its axis.
        internal sealed class Builder
        {
            private readonly List<Vector3> vertices=new(2048);
            private readonly List<Vector2> attributes=new(2048);
            private readonly List<int> indices=new(8000);
            private readonly int[] cache;
            private readonly int[] corners=new int[8];
            private readonly int[] stride;
            private readonly int n, layers;

            internal Builder(int width,int height)
            {
                n=width;
                layers=height;
                stride=new[]{1,n,n*n};
                cache=new int[n*n*height*3];
                for (int i=0;i<8;i++)
                    corners[i]=(i&1)+((i>>1)&1)*n+(i>>2)*n*n;
            }

            internal void Build(Mesh mesh,Vector3[] points,Vector2[] uv,short[] density)
            {
                vertices.Clear();
                attributes.Clear();
                indices.Clear();
                Array.Clear(cache,0,cache.Length);
                int slab=n*n;
                for (int z=0;z<layers-1;z++)
                for (int y=0;y<n-1;y++)
                for (int x=0;x<n-1;x++)
                {
                    int i=z*slab+y*n+x;
                    int mask=(density[i]>0?1:0) | (density[i+1]>0?2:0) |
                        (density[i+n]>0?4:0) | (density[i+n+1]>0?8:0) |
                        (density[i+slab]>0?16:0) | (density[i+slab+1]>0?32:0) |
                        (density[i+slab+n]>0?64:0) | (density[i+slab+n+1]>0?128:0);
                    if (mask==0 || mask==255) continue;
                    foreach (int e in Cases[mask])
                    {
                        int a=i+corners[Start[e]], axis=e/4;
                        int slot=3*a+axis;
                        if (cache[slot]==0)
                        {
                            int b=a+stride[axis];
                            float t=density[a]/(float)(density[a]-density[b]);
                            vertices.Add(Vector3.LerpUnclamped(points[a],points[b],t));
                            attributes.Add(Vector2.LerpUnclamped(uv[a],uv[b],t));
                            cache[slot]=vertices.Count;
                        }
                        indices.Add(cache[slot]-1);
                    }
                }
                mesh.Clear();
                mesh.SetVertices(vertices);
                mesh.SetUVs(0,attributes);
                mesh.SetTriangles(indices,0);
                if (vertices.Count!=0) mesh.RecalculateNormals();
            }
        }
    }
}
