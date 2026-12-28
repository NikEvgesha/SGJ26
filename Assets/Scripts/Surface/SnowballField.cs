using System.Collections.Generic;
using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    internal sealed partial class IceVolume
    {
        private const int SnowLayers=3;

        // One neighbourhood per moving ball. Only refresh after travelling several
        // metres, even if the player changes direction or stops and starts again.
        internal sealed class SnowTrail
        {
            internal readonly List<int> tiles=new();
            internal Vector3 origin;
        }

        internal float SweepSnow(SnowTrail trail,Vector3 from,Vector3 to,float radius)
        {
            Vector3 middle=(from+to)*.5f;
            float reach=(to-from).magnitude*.5f+radius+snowDepth+.36f;
            float limit=reach*reach;
            if (trail.tiles.Count==0 || (trail.origin-middle).sqrMagnitude>9)
            {
                trail.origin=middle;
                trail.tiles.Clear();
                for (int tile=0;tile<bounds.Length;tile++)
                    if (bounds[tile].SqrDistance(middle)<=(reach+5)*(reach+5)) trail.tiles.Add(tile);
            }
            touchedBlocks.Clear();
            float volume=0;
            foreach (int tile in trail.tiles)
            {
                if (bounds[tile].SqrDistance(middle)>limit) continue;
                for (int id=offsets[tile];id<offsets[tile+1];id++)
                {
                    if (blocks[id].bounds.SqrDistance(middle)>limit) continue;
                    float collected=CollectSnow(id,from,to,radius);
                    if (collected<=0) continue;
                    volume+=collected;
                    if (Carved!=null) touchedBlocks.Add(id);
                }
            }
            // Heat zero encodes a swept strip. Reuse the reliable cut queue and
            // its snapshot/repair fallback, without awarding any melting credit.
            if (touchedBlocks.Count>0) Carved?.Invoke(new Stroke(from,radius,0,touchedBlocks.ToArray(),to));
            return volume;
        }

        private float CollectSnow(int id,Vector3 from,Vector3 to,float radius)
        {
            if (Clear(id)) return 0;
            // Don't populate or evict a 3D grid just to reject nearby quads.
            // Use the very same interpolation order as Grid on a cache miss.
            ref var q=ref blocks[id];
            var cached=q.grid?.points;
            float top=layerHeight[Cells];
            Column left=default,right=default;
            var field=edits.TryGetValue(id,out var part) ? part.field : intact;
            // On a moving stroke only collect samples entering the footprint.
            // The starting disc was already swept on the previous tick. Testing
            // it in its own tangent plane keeps the rule stable across slopes.
            bool seed=from.Equals(to);
            var up=from.normalized;
            var endUp=to.normalized;
            var axis=Vector3.ProjectOnPlane(to-from,up);
            float radius2=radius*radius;
            float inverse=1/Mathf.Max(axis.sqrMagnitude,.000001f);
            float area=0;
            // One density sample per pass. The last pass stops at the ice.
            int first=Cells-SnowLayers+1;
            for (int xy=0;xy<Slab;xy++)
            {
                int x=xy%Width,y=xy/Width;
                if (cached==null && x==0)
                {
                    left=Column.Mix(q.a,q.d,y,Cells);
                    right=Column.Mix(q.b,q.c,y,Cells);
                }
                var sample=cached!=null ? cached[Cells*Slab+xy] : Column.Mix(left,right,x,Cells).At(top);
                Vector3 v=sample-from;
                float h=Vector3.Dot(v,up);
                if (Mathf.Abs(h)>snowDepth+.29f) continue;
                v-=up*h;
                if (seed)
                {
                    if (v.sqrMagnitude>radius2) continue;
                }
                else
                {
                    if (v.sqrMagnitude<=radius2) continue;
                    float t=Vector3.Dot(v,axis)*inverse;
                    if (t<=0) continue;
                    var offset=t<1 ? v-axis*t : Vector3.ProjectOnPlane(sample-to,endUp);
                    if (offset.sqrMagnitude>radius2) continue;
                }
                int z=Cells;
                while (z>=first && field[z*Slab+xy]<=0) z--;
                if (z<first) continue;
                if (part==null)
                {
                    part=Activate(id);
                    field=part.field;
                }
                // Place each successive zero crossing at 1/3, 2/3 and 3/3
                // of the snow depth without modifying any lower samples.
                int k=z*Slab+xy;
                float surface=thickness-(Cells-z+1)*snowDepth/SnowLayers;
                float inset=(layerHeight[z]-surface)/(layerHeight[z]-layerHeight[z-1]);
                field[k]=(short)-Mathf.Max(1,Mathf.RoundToInt(intact[k-Slab]*inset/(1-inset)));
                float wx=x==0 || x==Cells ? .5f : 1;
                float wy=y==0 || y==Cells ? .5f : 1;
                area+=wx*wy;
            }
            if (area==0) return 0;
            Schedule(id);
            return area*q.area*snowDepth/(Cells*Cells*SnowLayers);
        }
    }
}
