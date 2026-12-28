using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using TileDescriptor=LittlePlanet.PlanetSystem.TileTopologyBuilder.TileDescriptor;

namespace LittlePlanet.PlanetSystem
{
    // Course numbers are shared by the lobby. Only immutable map data may
    // influence them, never the current melt, camera or local player slot.
    internal sealed class LandingSites
    {
        internal const int BaseLimit=4, North=BaseLimit, South=North+1, MaxSites=South+1;
        private static readonly ConditionalWeakTable<PlanetLayout,LandingSites> Cache=new();
        private readonly string revision;
        private readonly (int tile,Vector3 up,Vector3 forward,Vector3 look,string name,string hint)[] sites=
            new (int,Vector3,Vector3,Vector3,string,string)[MaxSites];
        internal int Count { get; private set; }
        internal int BaseCount { get; }
        internal bool HasPoles => Count==MaxSites;
        internal int Tile(int site) => sites[site].tile;
        internal Vector3 Normal(int site) => sites[site].up;
        internal Vector3 Forward(int site) => sites[site].forward;
        internal Vector3 Look(int site) => sites[site].look;
        internal string Name(int site) => sites[site].name;
        internal string ShortName(int site) => site switch
        {
            North=>"Север", South=>"Юг",
            1 when Name(site)=="Озёрный берег"=>"Берег",
            _=>Name(site)
        };
        internal string Description(int site) => sites[site].hint;

        internal static LandingSites For(PlanetLayout map) => For(map,null,null);

        // Planet already built both collections when generating terrain. Reuse
        // them for the initial survey without retaining them in the cache.
        internal static LandingSites For(PlanetLayout map,List<TileDescriptor> grid,Dictionary<Vector3,float> heights)
        {
            string revision=map.Revision;
            if (Cache.TryGetValue(map,out var found))
            {
                if (found.revision==revision) return found;
                Cache.Remove(map);
            }
            grid??=PlanetLayout.Grid(map.MapRadius);
            var result=new LandingSites(map,revision,grid,heights??map.BuildHeights(grid));
            Cache.Add(map,result);
            return result;
        }

        // Share the footprint with SurfaceSession and SurfaceLandmarks. The
        // crew can face a landmark while the shuttle rests off their path.
        internal static Vector3 Slot(Vector3 up,Vector3 heading,int slot,float radius)
        {
            if (slot==0) return up;
            float angle=360f*(slot-1)/(PlanetSteamSession.PlayerLimit-1);
            return (up+Quaternion.AngleAxis(angle,up)*heading*(1.45f/radius)).normalized;
        }

        internal static Vector3 PadNormal(Vector3 up,Vector3 forward,float radius) =>
            (up*radius+forward*5.7f+Vector3.Cross(up,forward)*3.1f).normalized;

        internal static Quaternion PadRotation(Vector3 up,Vector3 forward,Vector3 padUp) =>
            Quaternion.LookRotation(Vector3.ProjectOnPlane(-Vector3.Cross(up,forward)-.56f*forward,padUp),padUp);

        internal static Vector3 Leg(Quaternion rotation,int side,int end) =>
            rotation*new Vector3(side*1.28f,0,end*1.49f)/StationView.SuitScale;

        private static Vector3 East(Vector3 up)
        {
            var east=Vector3.Cross(Vector3.up,up).normalized;
            return east.sqrMagnitude<.1f ? Vector3.forward : east;
        }

        private LandingSites(PlanetLayout map,string revision,List<TileDescriptor> grid,Dictionary<Vector3,float> heights)
        {
            this.revision=revision;
            float radius=map.MapRadius;
            var survey=new Survey(map,grid,heights);
            Vector3 At(int i) => grid[i].Center.normalized;
            var start=At(map.Landing);
            sites[Count++]=(map.Landing,start,East(start),East(start),"База","Первая площадка экспедиции");

            // Surveyed anchors in the authored topology. At small trial radii
            // the same 6.5 m pad offset spans more tiles. Move along the shore
            // to retain a roughly five-second approach to basin 2154.
            bool small=radius<75,medium=radius<100;
            Add(small ? 1337 : medium ? 1334 : 2220,small ? -20 : medium ? -160 : 80,
                2154,"Озёрный берег","Прямо по курсу — озеро подо льдом");
            Add(small ? 2464 : 2463,small ? -100 : medium ? -60 : -70,
                1519,"Плато","Высокий берег над восточной долиной");
            Add(1087,30,1534,"Равнина","Пологий склон на западе планеты");
            BaseCount=Count;
            // Save IDs 0–3 keep their old meaning. Only offer the polar
            // pair when both crew and shuttle can land in both hemispheres.
            if (BaseCount==BaseLimit)
            {
                Add(765,-10,16,"Северный полюс","Прямо по курсу — Северный полюс",1);
                if (Count>North)
                    Add(1765,-170,36,"Южный полюс","Прямо по курсу — Южный полюс",-1);
                if (!HasPoles) Count=BaseCount;
            }

            void Add(int anchor,float yaw,int target,string name,string hint,int pole=0)
            {
                bool known=pole!=0 || map.Wet(target);
                bool Try(int tile)
                {
                    var up=At(tile);
                    for (int i=0;i<Count;i++)
                        if (Vector3.Dot(sites[i].up,up)>.91f) return false;
                    var east=East(up);
                    var forward=Quaternion.AngleAxis(yaw,up)*east;
                    var look=known ? Vector3.ProjectOnPlane(At(target),up).normalized : east;
                    if (look.sqrMagnitude<.1f || !survey.Safe(tile,up,forward,look,pole)) return false;
                    if (pole!=0 || (known && tile==anchor)) sites[Count++]=(tile,up,forward,look,name,hint);
                    else
                    {
                        sites[Count]=(tile,up,forward,look,$"Сектор {Count+1}","Запасная площадка для разведки");
                        Count++;
                    }
                    return true;
                }

                if (Try(anchor)) return;
                // A workshop edit can flood an anchor or put the base there.
                // Keep the closest safe alternative, resolving ties by tile ID.
                var options=new List<(int distance,int tile)>();
                var aim=At(anchor);
                foreach (var t in grid)
                {
                    if (t.Index==anchor || map.GroundRadius(t.Index)<survey.Dry) continue;
                    var p=t.Center.normalized;
                    if (pole==0 ? Mathf.Abs(p.y)>survey.Belt : p.y*pole<.90631f) continue; // 65° or higher
                    options.Add((Mathf.RoundToInt((p-aim).sqrMagnitude*10000),t.Index));
                }
                options.Sort();
                foreach (var option in options) if (Try(option.tile)) return;
            }
        }

        // Test the bare ground at maximum water, including guest positions
        // and all four feet. A dry tile centre alone can hide a submerged leg.
        private sealed class Survey
        {
            private readonly List<TileDescriptor> grid;
            private readonly Dictionary<Vector3,float> heights;
            private readonly float radius,datum;
            internal readonly float Dry,Belt=Mathf.Sin((PlanetLayout.Latitude-.15f)*Mathf.Deg2Rad);

            internal Survey(PlanetLayout map,List<TileDescriptor> grid,Dictionary<Vector3,float> heights)
            {
                this.grid=grid;
                this.heights=heights;
                radius=map.MapRadius;
                datum=map.MapDatum;
                Dry=map.WaterRadius+.32f+.10f; // SampleScene meltwater rise + boot clearance.
            }

            internal bool Safe(int tile,Vector3 up,Vector3 forward,Vector3 look,int pole)
            {
                for (int i=0;i<PlanetSteamSession.PlayerLimit;i++)
                    if (!Probe(tile,Slot(up,look,i,radius),pole,out _)) return false;
                var pad=PadNormal(up,forward,radius);
                if (!Probe(tile,pad,pole,out _)) return false;
                var rotation=PadRotation(up,forward,pad);
                float min=float.MaxValue,max=0;
                for (int side=-1;side<=1;side+=2)
                for (int end=-1;end<=1;end+=2)
                {
                    var point=(pad*radius+Leg(rotation,side,end)).normalized;
                    if (!Probe(tile,point,pole,out float bed)) return false;
                    float level=bed*Vector3.Dot(pad,point);
                    min=Mathf.Min(min,level);
                    max=Mathf.Max(max,level);
                }
                return max-min<.20f;
            }

            // Walk local neighbours to the nearest fan. The map's centroids
            // form an approximate Voronoi grid, so also check adjacent fans.
            private bool Probe(int tile,Vector3 point,int pole,out float bed)
            {
                bed=0;
                if (pole==0 ? Mathf.Abs(point.y)>Belt : point.y*pole<.86603f) return false; // entire pad above 60°
                float best=Vector3.Dot(grid[tile].Center,point);
                int current;
                do
                {
                    current=tile;
                    foreach (int n in grid[current].NeighborIndices)
                    {
                        float d=Vector3.Dot(grid[n].Center,point);
                        if (d<=best) continue;
                        best=d;
                        tile=n;
                    }
                } while (current!=tile);
                if (Fan(grid[tile],point,out bed)) return bed>=Dry;
                foreach (int n in grid[tile].NeighborIndices)
                    if (Fan(grid[n],point,out bed)) return bed>=Dry;
                return false;
            }

            private bool Fan(TileDescriptor tile,Vector3 point,out float bed)
            {
                bed=0;
                var a=tile.Center.normalized;
                var b=tile.Corners[^1].normalized;
                foreach (var corner in tile.Corners)
                {
                    var c=corner.normalized;
                    const float epsilon=-.000001f;
                    if (Vector3.Dot(Vector3.Cross(a,b),point)>=epsilon &&
                        Vector3.Dot(Vector3.Cross(b,c),point)>=epsilon &&
                        Vector3.Dot(Vector3.Cross(c,a),point)>=epsilon)
                    {
                        var origin=a*(datum+heights[a]);
                        var normal=Vector3.Cross(b*(datum+heights[b])-origin,c*(datum+heights[c])-origin).normalized;
                        float slope=Vector3.Dot(normal,point);
                        if (slope<.9063f) { bed=0; return true; } // over 25 degrees
                        bed=Vector3.Dot(normal,origin)/slope;
                    }
                    b=c;
                }
                return bed>0;
            }
        }
    }
}
