using System;
using System.Collections.Generic;
using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    internal sealed partial class IceVolume
    {
        // Host only. A node is a continuous run of solid samples in one radial
        // column. A roof is supported if any route reaches the bed or uncut ice.
        private readonly Queue<int> inspectQueue=new();
        private readonly Dictionary<(Vector3,Vector3),(int id,int start,int stride)> sides=new();
        private readonly List<(int id,int xy,int bottom,int top)> island=new();
        private int pass;

        private void Inspect(int id)
        {
            var part=edits[id];
            if (part.inspect) return;
            if (part.visited==null)
            {
                part.visited=new ushort[Slab*2];
                ref var q=ref blocks[id];
                // Shared quad sides run in opposite directions, even across tiles.
                sides[(q.a.floor,q.b.floor)]=(id,0,1);
                sides[(q.b.floor,q.c.floor)]=(id,Cells,Width);
                sides[(q.c.floor,q.d.floor)]=(id,Slab-1,-1);
                sides[(q.d.floor,q.a.floor)]=(id,Cells*Width,-Width);
            }
            part.inspect=true;
            inspectQueue.Enqueue(id);
        }

        // Check a few changed blocks per tick. Follow connections across as
        // many blocks as necessary, so a cut at a seam cannot split a bridge.
        internal void Settle(SurfacePose local,Dictionary<ulong,SurfacePose> others,HashSet<int> moved)
        {
            if (inspectQueue.Count==0) return;
            pass++;
            int budget=Math.Min(8,inspectQueue.Count);
            double until=Time.realtimeSinceStartupAsDouble+.0015;
            while (budget-->0)
            {
                int id=inspectQueue.Dequeue();
                var part=edits[id];
                part.inspect=false;
                var field=part.field;
                for (int xy=0;xy<Slab;xy++)
                for (int k=xy+Slab*2;k<Slab*(Cells+1);k+=Slab)
                {
                    if (field[k]<=0 || field[k-Slab]>0) continue;
                    island.Clear();
                    if (Visit(id,xy,k/Slab) || island.Count==0 || Supported()) continue;
                    int drop=Clearance();
                    if (drop==0) continue;
                    if (Occupied(drop,local,others)) { Inspect(id); continue; }
                    foreach (var run in island)
                    {
                        var density=edits[run.id].field;
                        for (int z=run.bottom;z<=run.top;z++)
                        {
                            int from=run.xy+z*Slab, to=from-drop*Slab;
                            density[to]=Math.Min(density[from],intact[to]);
                            density[from]=(short)-intact[Slab];
                        }
                        Schedule(run.id);
                        Inspect(run.id);
                        moved.Add(run.id);
                    }
                }
                if (Time.realtimeSinceStartupAsDouble>=until) break;
            }
        }

        // True means a guaranteed support. The second half of visited stores
        // runs already proven stable during this pass.
        private bool Visit(int id,int xy,int z)
        {
            var part=edits[id];
            var field=part.field;
            if (field[xy+z*Slab]<=0) return false;
            var seen=part.visited;
            if (part.pass!=pass)
            {
                part.pass=pass;
                Array.Clear(seen,0,seen.Length);
            }
            if ((seen[xy]&(1<<z))!=0) return (seen[Slab+xy]&(1<<z))!=0;
            int lo=z,hi=z;
            while (lo>1 && field[xy+(lo-1)*Slab]>0) lo--;
            if (lo==1) return true;
            while (hi<Cells && field[xy+(hi+1)*Slab]>0) hi++;
            seen[xy]|=(ushort)((2<<hi)-(1<<lo));
            island.Add((id,xy,lo,hi));
            return false;
        }

        private bool Across(Vector3 a,Vector3 b,int along,int z)
        {
            if (!sides.TryGetValue((b,a),out var side)) return true;
            return Visit(side.id,side.start+(Cells-along)*side.stride,z);
        }

        private bool Supported()
        {
            for (int i=0;i<island.Count;i++)
            {
                var (id,xy,bottom,top)=island[i];
                int x=xy%Width,y=xy/Width;
                ref var q=ref blocks[id];
                for (int z=bottom;z<=top;z++)
                {
                    if ((x>0 ? Visit(id,xy-1,z) : Across(q.d.floor,q.a.floor,Cells-y,z)) ||
                        (x<Cells ? Visit(id,xy+1,z) : Across(q.b.floor,q.c.floor,y,z)) ||
                        (y>0 ? Visit(id,xy-Width,z) : Across(q.a.floor,q.b.floor,x,z)) ||
                        (y<Cells ? Visit(id,xy+Width,z) : Across(q.c.floor,q.d.floor,Cells-x,z)))
                    {
                        foreach (var run in island)
                            edits[run.id].visited[Slab+run.xy]|=(ushort)((2<<run.top)-(1<<run.bottom));
                        return true;
                    }
                }
            }
            return false;
        }

        private int Clearance()
        {
            int drop=Cells;
            foreach (var run in island)
            {
                var field=edits[run.id].field;
                int z=run.bottom-1;
                while (z>0 && field[run.xy+z*Slab]<=0) z--;
                drop=Math.Min(drop,run.bottom-z-1);
            }
            return drop;
        }

        private bool Occupied(int drop,SurfacePose local,Dictionary<ulong,SurfacePose> others)
        {
            // Defer a landing over a player. Test the final body of the ice,
            // not just its surface, since physics queries can miss an overlap.
            foreach (var run in island)
            {
                var points=Grid(run.id).points;
                for (int z=run.bottom-drop;z<=run.top-drop;z++)
                {
                    var p=points[run.xy+z*Slab];
                    if (Inside(p,local)) return true;
                    foreach (var pose in others.Values) if (Inside(p,pose)) return true;
                }
            }
            return false;
        }

        private static bool Inside(Vector3 p,SurfacePose pose)
        {
            var feet=pose.up*pose.height;
            var axis=p-feet;
            var closest=feet+pose.up*Mathf.Clamp(Vector3.Dot(axis,pose.up),.17f,.9f);
            return (p-closest).sqrMagnitude<.55f*.55f;
        }
    }
}
