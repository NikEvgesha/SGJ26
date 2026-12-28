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
        // One bit per loose layer. Group runs by column before changing the field:
        // a hollow piece can cross the same column several times in any order.
        private readonly Dictionary<(int id,int xy),int> loose=new();
        private readonly List<(int id,int xy,int mask)> blocked=new();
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
            if (inspectQueue.Count==0 && blocked.Count==0) return;
            // A pile may now touch a fragment that was waiting for a player
            // to move. Keep it loose, but never put back ice melted meanwhile.
            foreach (var (id,xy,mask) in blocked)
            {
                var field=edits[id].field;
                int remaining=mask;
                for (int z=1;z<=Cells;z++)
                    if (field[xy+z*Slab]<=0) remaining&=~(1<<z);
                if (remaining!=0) loose[(id,xy)]=remaining;
            }
            blocked.Clear();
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
                    foreach (var run in island)
                    {
                        var key=(run.id,run.xy);
                        loose.TryGetValue(key,out int mask);
                        loose[key]=mask | ((2<<run.top)-(1<<run.bottom));
                    }
                }
                if (Time.realtimeSinceStartupAsDouble>=until) break;
            }
            // Discover first. Landing on a ridge must not turn the rest of the
            // detached ice into a supported roof halfway through this pass.
            foreach (var entry in loose)
            {
                var (id,xy)=entry.Key;
                if (!CompactColumn(id,xy,entry.Value,local,others))
                {
                    blocked.Add((id,xy,entry.Value));
                    continue;
                }
                Schedule(id);
                Inspect(id);
                moved.Add(id);
            }
            loose.Clear();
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

        // Pack toward the bed along this column's own radial axis. A fixed
        // layer starts a new pile, so material never falls through a cave roof.
        private bool CompactColumn(int id,int xy,int looseMask,SurfacePose local,
            Dictionary<ulong,SurfacePose> others)
        {
            var field=edits[id].field;
            var points=Grid(id).points;
            // Accumulate metres, not sample counts. Carry rounding between
            // fragments until the next fixed layer, then start a fresh pile.
            Span<short> targets=stackalloc short[Cells+1];
            int next=1,destinations=0;
            float pending=0;
            bool empty=true;
            for (int z=1;z<=Cells;z++)
            {
                if ((looseMask & (1<<z))==0)
                {
                    if (field[xy+z*Slab]>0) { next=z+1; pending=0; empty=true; }
                    continue;
                }
                pending+=layerDepth[z];
                while (next<=z && (empty || pending>=layerDepth[next]*.5f))
                {
                    int to=xy+next*Slab;
                    var point=points[to];
                    if (Inside(point,local)) return false;
                    foreach (var pose in others.Values) if (Inside(point,pose)) return false;
                    targets[next]=Math.Min(field[xy+z*Slab],intact[to]);
                    destinations|=1<<next;
                    pending-=layerDepth[next++];
                    empty=false;
                }
            }

            // Commit only after every destination has passed the player check.
            for (int z=1;z<=Cells;z++)
            {
                if ((destinations & (1<<z))!=0) field[xy+z*Slab]=targets[z];
                else if ((looseMask & (1<<z))!=0) field[xy+z*Slab]=(short)-intact[Slab];
            }
            if ((destinations & 2)!=0) field[xy]=(short)-targets[1];
            return true;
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
