using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace LittlePlanet.PlanetSystem
{
    internal sealed partial class IceVolume
    {
        // Only the two outer half-edges of each terrain triangle can meet
        // a cleared tile. Pair them once; render just the exposed boundary.
        private int[] across;
        private Part cliffs;
        private bool cliffsDirty;
        private readonly List<Vector3> cliffPoints=new();
        private readonly List<Vector2> cliffUV=new();
        private readonly List<int> cliffFaces=new();

        private void PairEdges()
        {
            across=new int[blocks.Length];
            Array.Fill(across,-1);
            var open=new Dictionary<(Vector3,Vector3),int>();
            for(int id=1;id<blocks.Length;id+=3)
            {
                ref var l=ref blocks[id];
                ref var r=ref blocks[id+1];
                Pair(id,l.a.floor,l.b.floor);
                Pair(id+1,r.d.floor,r.a.floor);
            }

            void Pair(int id,Vector3 a,Vector3 b)
            {
                if(!open.TryGetValue((b,a),out int other)) { open.Add((a,b),id); return; }
                open.Remove((b,a));
                across[id]=other;
                across[other]=id;
            }
        }

        private void PublishCliffs()
        {
            if(!cliffsDirty) return;
            cliffsDirty=false;
            if(across==null) PairEdges();
            cliffPoints.Clear();
            cliffUV.Clear();
            cliffFaces.Clear();
            if(cleared<bounds.Length)
            for(int id=0;id<blocks.Length;id++)
            {
                if(across[id]<0 || !Clear(across[id]) || Clear(id)) continue;
                bool first=id%3==1;
                if(edits.TryGetValue(id,out var part))
                {
                    CutFace(Grid(id),part.field,first ? 0 : Cells*Width,first ? 1 : -Width);
                    continue;
                }
                ref var q=ref blocks[id];
                var a=first ? q.a : q.d;
                var b=first ? q.b : q.a;
                int start=cliffPoints.Count;
                CliffVertex(a.floor,new Vector2(thickness,0));
                CliffVertex(b.floor,new Vector2(thickness,0));
                CliffVertex(b.At(thickness),Vector2.zero);
                CliffVertex(a.At(thickness),Vector2.zero);
                CliffFace(start);
            }
            cliffs??=MakePart(true);
            cliffs.collider.sharedMesh=null;
            var mesh=cliffs.mesh;
            mesh.Clear();
            mesh.indexFormat=IndexFormat.UInt32;
            mesh.SetVertices(cliffPoints);
            mesh.SetUVs(0,cliffUV);
            mesh.SetTriangles(cliffFaces,0);
            if(cliffPoints.Count>0) mesh.RecalculateNormals();
            cliffs.Publish();
        }

        // Clip against the same density samples and iso-level as MarchingCubes
        // to preserve excavated tunnels when the neighbouring fan is removed.
        private void CutFace(GridSamples grid,short[] field,int origin,int stride)
        {
            for(int z=0;z<Layers-1;z++)
            for(int x=0;x<Cells;x++)
            {
                int i=origin+x*stride+z*Slab;
                int start=cliffPoints.Count;
                Edge(i,i+stride);
                Edge(i+stride,i+stride+Slab);
                Edge(i+stride+Slab,i+Slab);
                Edge(i+Slab,i);
                CliffFace(start);
            }

            void Edge(int a,int b)
            {
                if(field[a]>0) CliffVertex(grid.points[a],grid.uv[a]);
                if((field[a]>0)==(field[b]>0)) return;
                float t=(float)field[a]/(field[a]-field[b]);
                CliffVertex(Vector3.LerpUnclamped(grid.points[a],grid.points[b],t),
                    Vector2.LerpUnclamped(grid.uv[a],grid.uv[b],t));
            }
        }

        private void CliffVertex(Vector3 p,Vector2 uv)
        {
            cliffPoints.Add(p);
            cliffUV.Add(uv);
        }

        private void CliffFace(int start)
        {
            for(int n=start+2;n<cliffPoints.Count;n++)
            {
                cliffFaces.Add(start);
                cliffFaces.Add(n-1);
                cliffFaces.Add(n);
            }
        }
    }
}
