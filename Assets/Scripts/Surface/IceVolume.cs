using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace LittlePlanet.PlanetSystem
{
    // Each triangle of the original hex/pentagon fan is partitioned into three
    // quadrilaterals. Extruding those quads makes a hexahedral grid that follows
    // the curved terrain, including the poles. No overlapping per-tile walls.
    internal sealed partial class IceVolume : IDisposable
    {
        internal const int Cells=14, Width=Cells+1, Layers=Cells+2;
        private const int Slab=Width*Width, Samples=Slab*Layers;
        // Keep all three sub-quads of a terrain triangle on the same page.
        private const int PageSize=510;
        private const float Units=4096;
        internal const float OriginalThickness=2.1f;
        internal float Thickness => thickness;
        // Bed to surface. Keep two fine layers at the floor and four at the
        // top. Distribute only the extra depth over the interior, in 42 parts.
        private static readonly byte[] ExtraDepth={0,0,2,4,6,7,7,7,6,3,0,0,0,0};
        private readonly float[] layerHeight=new float[Layers],layerDepth=new float[Layers];
        private readonly float snowDepth;
        private float maxLayerDepth;

        internal static readonly int Mask=LayerMask.GetMask("SurfaceIce");
        private readonly Planet planet;
        private readonly float thickness, latitude, highWater;
        private readonly GameObject root;
        private readonly Material material;
        private readonly Quad[] blocks;
        private readonly int[] offsets;
        private readonly Bounds[] bounds;
        private readonly Part[] pages;
        private readonly Dictionary<int,Part> edits=new();
        private readonly Queue<int> dirty=new();
        private readonly List<int> distant=new();
        private readonly Plane[] frustum=new Plane[6];
        private float nextVisible;
        private Vector3 lastEye;
        private readonly HashSet<int> dirtyPages=new();
        private readonly List<int> touchedBlocks=new();
        internal event Action<Stroke> Carved;

        // Only the host chooses a point, strength and affected block IDs. Reliable
        // delivery replays the same integer density updates on the same base field.
        internal readonly struct Stroke
        {
            internal readonly Vector3 Point,End;
            internal readonly float Radius;
            internal readonly int Heat;
            internal readonly int[] Blocks;

            internal Stroke(Vector3 point,float radius,int heat,int[] blocks,Vector3 end=default)
            {
                Point=point;
                End=end;
                Radius=radius;
                Heat=heat;
                Blocks=blocks;
            }
        }
        private readonly MarchingCubes.Builder builder=new(Width,Layers);
        // Geometry is immutable. Reuse coordinates between heat tests, replay
        // and polygonisation. Bound the cache even on a heavily mined world.
        private sealed class GridSamples
        {
            public readonly Vector3[] points=new Vector3[Samples];
            public readonly Vector2[] uv=new Vector2[Samples];
            public int owner=-1;
        }
        private readonly GridSamples[] recent=new GridSamples[96];
        private int nextGrid;
        private readonly short[] intact=new short[Samples];
        private readonly List<int> indices=new(PageSize*6);
        private readonly double accessible, totalVolume;
        private double removed;
        internal float MeltFraction => (float)(removed/accessible);
        internal float GlobalMeltFraction => Mathf.Clamp01((float)(removed/totalVolume));
        // Density records keep their original nonnegative IDs. Soil has a
        // separate key so live irrigation never has to resend an ice field.
        internal IEnumerable<int> Modified
        {
            get
            {
                if (biomes!=null) yield return ClimateRecord;
                foreach (int id in edits.Keys) if (!Clear(id)) yield return id;
                foreach (int id in gardens.Keys) yield return ~id;
                if (seedBlock>=0) yield return TreeRecord;
                for (int i=0;i<balls.Count;i++) yield return BallRecord+i;
            }
        }
        internal int BlockCount => blocks.Length;
        internal void PlaceShuttleShadow(Vector3 position,Vector3 forward)
        {
            material.SetVector("_LandingPad",position);
            material.SetVector("_ShuttleForward",forward);
        }
        internal float TileDistanceSquared(int index,Vector3 position) => bounds[index].SqrDistance(position);

        private struct Column
        {
            public Vector3 floor, axis;
            public float edge, bedRadius;

            public Column(Vector3 p,float e)
            {
                floor=p;
                axis=p.normalized;
                edge=e;
                bedRadius=p.magnitude;
            }

            // Symmetric interpolation gives matching samples on reversed edges.
            public static Column Mix(Column a,Column b,int i,int count)
            {
                if (i==0) return a;
                if (i==count) return b;
                int j=count-i;
                return new Column
                {
                    floor=(a.floor*j+b.floor*i)/count,
                    axis=(a.axis*j+b.axis*i)/count,
                    edge=(a.edge*j+b.edge*i)/count,
                    bedRadius=(a.bedRadius*j+b.bedRadius*i)/count
                };
            }

            public Vector3 At(float height) => floor+axis*height;
        }

        private struct Quad
        {
            public GridSamples grid;
            public Column a,b,c,d;
            public Bounds bounds;
            public float area;
        }

        // Unity can reject reassigning the same mesh after it was detached
        // while the planet was inactive. Retain only the failed bindings.
        private readonly HashSet<Part> pendingColliders=new();

        internal void RestoreColliders()
        {
            if (pendingColliders.Count==0) return;
            foreach (var part in pendingColliders)
            {
                // A later cut or a drone may have emptied the mesh in the hub.
                if (part.renderer.enabled && part.collider.sharedMesh!=part.mesh)
                    part.collider.sharedMesh=part.mesh;
            }
            PlayLog.Event($"ice colliders restored at landing={pendingColliders.Count}");
            pendingColliders.Clear();
        }

        private sealed class Part
        {
            private readonly HashSet<Part> pending;
            public Part(HashSet<Part> pending) => this.pending=pending;

            public Mesh mesh;
            public MeshCollider collider;
            public MeshRenderer renderer;
            public short[] field;
            public bool scheduled, published;
            public bool inspect;
            public ushort[] visited;
            public int pass;

            public void Publish()
            {
                // Callers detach before editing the mesh.
                renderer.enabled=mesh.vertexCount>0 && mesh.GetIndexCount(0)!=0;
                if (!renderer.enabled) return;
                collider.sharedMesh=mesh;
                if (collider.sharedMesh!=mesh) pending.Add(this);
            }
        }

        public IceVolume(Planet planet,List<Vector3> floor,float thickness,float latitude)
            : this(planet,floor,thickness,latitude,planet.Tiles,planet.HighWater) { }

        internal IceVolume(Planet planet,List<Vector3> floor,float thickness,float latitude,IReadOnlyList<Tile> terrain,float highWater)
        {
            this.planet=planet;
            this.thickness=thickness;
            snowDepth=Mathf.Min(.42f,thickness*.2f);
            InitializeDepth();
            this.latitude=latitude;
            this.highWater=highWater;
            root=new GameObject("Snow mantle");
            root.transform.SetParent(planet.transform,false);
            material=new Material(Resources.Load<Shader>("CaveIce"));
            material.SetFloat("_Latitude",latitude);
            material.SetFloat("_SnowDepth",snowDepth);
            int tiles=terrain.Count;
            blocks=new Quad[(floor.Count-tiles)*3];
            offsets=new int[tiles+1];
            bounds=new Bounds[tiles];
            int src=0,dst=0;
            foreach (var tile in terrain)
            {
                int id=tile.Index;
                offsets[id]=dst;
                var center=new Column(floor[src++],1);
                var box=new Bounds(center.floor,Vector3.zero);
                int count=tile.Corners.Count;
                for (int j=0;j<count;j++)
                {
                    var b=new Column(floor[src+j],0);
                    var c=new Column(floor[src+(j+1)%count],0);
                    var ab=Column.Mix(center,b,1,2);
                    var bc=Column.Mix(b,c,1,2);
                    var ca=Column.Mix(c,center,1,2);
                    var mid=Column.Mix(ab,c,1,3);
                    Add(center,ab,mid,ca);
                    Add(b,bc,mid,ab);
                    Add(c,ca,mid,bc);
                }
                src+=count;
                bounds[id]=box;

                void Add(Column a,Column b,Column c,Column d)
                {
                    var region=new Bounds(a.floor,Vector3.zero);
                    region.Encapsulate(b.floor); region.Encapsulate(c.floor); region.Encapsulate(d.floor);
                    region.Encapsulate(a.At(thickness)); region.Encapsulate(b.At(thickness));
                    region.Encapsulate(c.At(thickness)); region.Encapsulate(d.At(thickness));
                    region.Expand(.32f);
                    box.Encapsulate(region);
                    float area=Vector3.Cross(c.floor-a.floor,d.floor-b.floor).magnitude*.5f;
                    blocks[dst++]=new Quad { a=a,b=b,c=c,d=d,bounds=region,area=area };
                }
            }
            offsets[tiles]=dst;
            double areaSum=0, totalArea=0;
            foreach (var block in blocks)
            {
                totalArea+=block.area;
                if (Mathf.Abs(block.bounds.center.normalized.y)<=latitude) areaSum+=block.area;
            }
            accessible=Math.Max(.001,areaSum*thickness);
            totalVolume=Math.Max(.001,totalArea*thickness);
            // Until the first cut, three coplanar quads share one triangle.
            pages=new Part[(blocks.Length+PageSize-1)/PageSize];
            for (int page=0;page<pages.Length;page++)
            {
                int first=page*PageSize, count=Math.Min(PageSize,blocks.Length-first);
                var vertices=new Vector3[count*4];
                var attrs=new Vector2[count*4];
                for (int i=0;i<count;i++)
                {
                    ref var q=ref blocks[first+i];
                    Set(i*4,q.a); Set(i*4+1,q.b); Set(i*4+2,q.c); Set(i*4+3,q.d);
                }
                var part=pages[page]=MakePart(false);
                part.mesh.vertices=vertices;
                part.mesh.uv=attrs;
                PublishPage(page);

                void Set(int i,Column p)
                {
                    vertices[i]=p.At(thickness);
                    attrs[i]=new Vector2(0,p.edge);
                }
            }
        }

        private void InitializeDepth()
        {
            float step=Mathf.Min(OriginalThickness,thickness)/Cells;
            float extra=Mathf.Max(0,thickness-OriginalThickness)/42;
            float bottom=0;
            layerHeight[0]=-step*.5f;
            for (int z=1;z<=Cells;z++)
            {
                float depth=step+extra*ExtraDepth[z-1];
                layerDepth[z]=depth;
                maxLayerDepth=Mathf.Max(maxLayerDepth,depth);
                layerHeight[z]=bottom+depth*.5f;
                bottom+=depth;
            }
            layerHeight[Layers-1]=thickness+step*.5f;
            for (int z=0;z<Layers;z++)
            {
                float distance=Mathf.Min(layerHeight[z],thickness-layerHeight[z]);
                short density=(short)Mathf.RoundToInt(Mathf.Min(.22f,distance)*Units);
                Array.Fill(intact,density,z*Slab,Slab);
            }
        }

        private Part MakePart(bool volume,Part part=null)
        {
            var obj=new GameObject(volume ? "Carved ice" : "Snow") { layer=LayerMask.NameToLayer("SurfaceIce") };
            obj.transform.SetParent(root.transform,false);
            var mesh=new Mesh { name=obj.name };
            if (volume) mesh.MarkDynamic();
            // Adding a collider after the filter would cook the still empty mesh.
            var collider=obj.AddComponent<MeshCollider>();
            collider.cookingOptions=MeshColliderCookingOptions.UseFastMidphase;
            obj.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=obj.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=material;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            part??=new Part(pendingColliders);
            part.mesh=mesh;
            part.renderer=renderer;
            part.collider=collider;
            return part;
        }

        private void PublishPage(int page)
        {
            int first=page*PageSize, end=Math.Min(blocks.Length,first+PageSize);
            indices.Clear();
            bool Cut(int index) => Clear(index) || edits.TryGetValue(index,out var part) && part.published;
            for (int i=first;i<end;i+=3)
            {
                int a=(i-first)*4;
                if (!Cut(i) && !Cut(i+1) && !Cut(i+2))
                {
                    indices.Add(a); indices.Add(a+4); indices.Add(a+8);
                    continue;
                }
                for (int j=0;j<3;j++,a+=4)
                {
                    if (Cut(i+j)) continue;
                    indices.Add(a); indices.Add(a+1); indices.Add(a+2);
                    indices.Add(a); indices.Add(a+2); indices.Add(a+3);
                }
            }
            var part=pages[page];
            part.collider.sharedMesh=null;
            part.mesh.SetTriangles(indices,0);
            part.mesh.RecalculateNormals();
            part.Publish();
        }

        private Part Activate(int id)
        {
            if (edits.TryGetValue(id,out var part)) return part;
            part=new Part(pendingColliders) {field=(short[])intact.Clone()};
            edits.Add(id,part);
            return part;
        }

        private GridSamples Grid(int id)
        {
            ref var q=ref blocks[id];
            if (q.grid!=null) return q.grid;
            var grid=recent[nextGrid]??=new GridSamples();
            nextGrid=(nextGrid+1)%recent.Length;
            if (grid.owner>=0) blocks[grid.owner].grid=null;
            grid.owner=id;
            q.grid=grid;
            for (int y=0;y<Width;y++)
            {
                var left=Column.Mix(q.a,q.d,y,Cells);
                var right=Column.Mix(q.b,q.c,y,Cells);
                for (int x=0;x<Width;x++)
                {
                    var col=Column.Mix(left,right,x,Cells);
                    for (int z=0;z<Layers;z++)
                    {
                        int k=z*Slab+y*Width+x;
                        float h=layerHeight[z];
                        grid.points[k]=col.At(h);
                        grid.uv[k]=new Vector2(thickness-h,col.edge);
                    }
                }
            }
            return grid;
        }

        // Integrate a spherical heat brush in world units. The signed field can
        // change at any depth, including above or beside an already empty cell.
        internal bool Carve(Vector3 p,float seconds,HashSet<int> changed,out double melted,float radius=.81f)
        {
            melted=0;
            if (seconds<=0 || !OpenWorld && Mathf.Abs(p.normalized.y)>latitude) return false;
            int heat=Mathf.Max(1,Mathf.RoundToInt(seconds*Units));
            bool modified=false;
            touchedBlocks.Clear();
            for (int tile=0;tile<bounds.Length;tile++)
            {
                if (bounds[tile].SqrDistance(p)>radius*radius) continue;
                for (int id=offsets[tile];id<offsets[tile+1];id++)
                {
                    if (blocks[id].bounds.SqrDistance(p)>radius*radius) continue;
                    if (!CarveBlock(id,p,radius,heat,out float weight)) continue;
                    if (weight>0) Inspect(id);
                    changed.Add(id);
                    if (Carved!=null) touchedBlocks.Add(id);
                    modified=true;
                    melted+=weight*blocks[id].area/(Cells*Cells);
                }
            }
            removed+=melted;
            if (touchedBlocks.Count>0) Carved?.Invoke(new Stroke(p,radius,heat,touchedBlocks.ToArray()));
            return modified;
        }

        private bool CarveBlock(int id,Vector3 p,float radius,int heat,out float weight)
        {
            if (Clear(id)) { weight=0; return false; }
            var points=Grid(id).points;
            float radiusSquared=radius*radius;
            // A small burner otherwise stalls between two coarse samples.
            // Test the extra radial span of each thick cell, retaining the
            // original footprint across the surface and on fine layers.
            float support=radius>=maxLayerDepth ? 0 : Mathf.InverseLerp(maxLayerDepth,.28f,radius)*.5f;
            float outer=radius+support*(maxLayerDepth-layerDepth[1]);
            float outerSquared=outer*outer;
            var axis=support>0 ? p.normalized : Vector3.zero;
            short[] field=edits.TryGetValue(id,out var part) ? part.field : intact;
            weight=0;
            bool touched=false, geometry=false;
            for (int k=Slab;k<Samples-Slab;k++)
            {
                ref readonly var point=ref points[k];
                float dx=point.x-p.x,dy=point.y-p.y,dz=point.z-p.z;
                float d2=dx*dx+dy*dy+dz*dz;
                if (d2>outerSquared) continue;
                if (support>0)
                {
                    float extra=(layerDepth[k/Slab]-layerDepth[1])*support;
                    float radial=Mathf.Abs(dx*axis.x+dy*axis.y+dz*axis.z);
                    float shift=Mathf.Min(extra,radial);
                    d2=Mathf.Max(0,d2-shift*(2*radial-shift));
                    if (d2>radiusSquared) continue;
                }
                if (!OpenWorld && Mathf.Abs(point.normalized.y)>latitude) continue;
                int old=field[k];
                int cut=Mathf.RoundToInt((Mathf.Sqrt(d2)-radius)*Units);
                // Keep samples outside the sphere intact and never refreeze.
                int value=Mathf.Max(cut,old-heat);
                if (value==0) value=-1;
                if (value>=old) continue;
                if (part==null)
                {
                    part=Activate(id);
                    field=part.field;
                }
                field[k]=(short)value;
                touched=true;
                // Marching Cubes only uses densities on edges crossing zero.
                // Heating a buried sample still changes the save and the replay.
                if (!geometry)
                {
                    bool solid=value>0;
                    geometry=(old>0)!=solid || (field[k-Slab]>0)!=solid || (field[k+Slab]>0)!=solid ||
                        (k%Width>0 && (field[k-1]>0)!=solid) ||
                        (k%Width<Cells && (field[k+1]>0)!=solid) ||
                        (k%Slab>=Width && (field[k-Width]>0)!=solid) ||
                        (k%Slab<Slab-Width && (field[k+Width]>0)!=solid);
                }
                if (old>0 && value<0)
                {
                    int xy=k%Slab;
                    float wx=xy%Width==0 || xy%Width==Cells ? .5f : 1;
                    float wy=xy/Width==0 || xy/Width==Cells ? .5f : 1;
                    weight+=wx*wy*layerDepth[k/Slab];
                }
            }
            if (geometry) Schedule(id);
            return touched;
        }

        internal void Replay(int id,Vector3 point,float radius,int heat,Vector3 end=default)
        {
            if ((uint)id>=blocks.Length) throw new InvalidDataException();
            if (heat==0) CollectSnow(id,point,end,radius);
            else CarveBlock(id,point,radius,heat,out _);
        }

        private void Schedule(int id)
        {
            if (gardens.TryGetValue(id,out var soil)) QueueSoil(id,soil);
            if (edits[id].scheduled) return;
            if (balls.Count!=0) InvalidateBallSupport(id);
            edits[id].scheduled=true;
            dirty.Enqueue(id);
        }

        private void Rebuild(int id)
        {
            var grid=Grid(id);
            var part=edits[id];
            part.scheduled=false;
            if (Clear(id)) return;
            if (across!=null && across[id]>=0 && Clear(across[id])) cliffsDirty=true;
            if (part.mesh==null) MakePart(true,part);
            part.collider.sharedMesh=null;
            builder.Build(part.mesh,grid.points,grid.uv,part.field);
            part.Publish();
            if (!part.published)
            {
                part.published=true;
                dirtyPages.Add(id/PageSize);
            }
        }

        private void PublishChanges()
        {
            foreach (int i in dirtyPages) PublishPage(i);
            dirtyPages.Clear();
            PublishCliffs();
            if (refreshClimate)
            {
                planet.FlushBiomes();
                refreshClimate=false;
            }
        }

        // Host physics is authoritative for everyone, even outside the camera.
        internal bool RestoreMeshes(double deadline)
        {
            while (dirty.Count>0)
            {
                Rebuild(dirty.Dequeue());
                if (Time.realtimeSinceStartupAsDouble>=deadline) break;
            }
            PublishChanges();
            return dirty.Count==0 && FlushSoil(deadline);
        }

        internal void Flush()
        {
            while (dirty.Count>0) Rebuild(dirty.Dequeue());
            foreach (int id in distant) Rebuild(id);
            distant.Clear();
            PublishChanges();
            FlushSoil(double.PositiveInfinity);
        }

        // Guests always receive the complete density field. Near the player
        // keep collisions current in every direction. Elsewhere combine edits
        // until visible, retaining the previous collider until its replacement.
        internal bool FlushNearby(Vector3 eye,Camera camera,double deadline)
        {
            const float near=22;
            bool Near(int id) => blocks[id].bounds.SqrDistance(eye)<=near*near;
            bool revisit=distant.Count>0 && (Time.unscaledTime>=nextVisible ||
                (eye-lastEye).sqrMagnitude>4);
            if (revisit)
            {
                lastEye=eye;
                nextVisible=Time.unscaledTime+.12f;
                for(int i=distant.Count-1;i>=0;i--)
                {
                    int id=distant[i];
                    if (!Near(id)) continue;
                    dirty.Enqueue(id);
                    distant[i]=distant[^1];
                    distant.RemoveAt(distant.Count-1);
                }
            }
            while (dirty.Count>0)
            {
                int id=dirty.Dequeue();
                if (!Near(id)) { distant.Add(id); continue; }
                Rebuild(id);
                if (Time.realtimeSinceStartupAsDouble>=deadline) break;
            }
            if (revisit && camera && dirty.Count==0 && Time.realtimeSinceStartupAsDouble<deadline)
            {
                GeometryUtility.CalculateFrustumPlanes(camera.projectionMatrix*camera.worldToCameraMatrix*
                    planet.transform.localToWorldMatrix,frustum);
                var viewer=planet.transform.InverseTransformPoint(camera.transform.position);
                int keep=0;
                for (int i=0;i<distant.Count;i++)
                {
                    int id=distant[i];
                    var box=blocks[id].bounds;
                    if (!GeometryUtility.TestPlanesAABB(frustum,box) || BehindPlanet(viewer,box))
                    {
                        distant[keep++]=id;
                        continue;
                    }
                    Rebuild(id);
                    if (Time.realtimeSinceStartupAsDouble<deadline) continue;
                    // Finish the rest next frame without starving new edits.
                    nextVisible=0;
                    while (++i<distant.Count) distant[keep++]=distant[i];
                    break;
                }
                distant.RemoveRange(keep,distant.Count-keep);
            }
            PublishChanges();
            bool planted=FlushSoil(deadline);
            return dirty.Count==0 && planted;
        }

        private static bool BehindPlanet(Vector3 viewer,Bounds box)
        {
            // Only cull if the entire bundle of sightlines crosses solid ground.
            Vector3 ray=box.center-viewer;
            float t=Mathf.Clamp01(-Vector3.Dot(viewer,ray)/Mathf.Max(.001f,ray.sqrMagnitude));
            float core=PlanetLayout.Datum+PlanetLayout.MinHeight-.5f-box.extents.magnitude;
            return (viewer+ray*t).sqrMagnitude<core*core;
        }

        // Look down from orbit. Only count consecutive empty samples from the
        // top, so a tunnel below an intact roof cannot open a hole on the globe.
        internal byte[] CaptureGlobe()
        {
            if (edits.Count==0 && cleared==0) return null;
            var map=new OrbitalMelt();
            MarkClimate(map);
            float sea=planet.CurrentWaterRadius;
            foreach (var pair in edits)
            {
                if (Clear(pair.Key)) continue;
                ref var q=ref blocks[pair.Key];
                var field=pair.Value.field;
                for (int y=0;y<Width;y++)
                {
                    var left=Column.Mix(q.a,q.d,y,Cells);
                    var right=Column.Mix(q.b,q.c,y,Cells);
                    for (int x=0;x<Width;x++)
                    {
                        int column=y*Width+x;
                        int z=Cells;
                        while (z>0 && field[z*Slab+column]<0) z--;
                        if (z==Cells) continue;
                        var sample=Column.Mix(left,right,x,Cells);
                        // The sea and bed share the same curved grid. Comparing a
                        // chord to a perfect sphere would flood dry banks on the globe.
                        // Reserve the final level for exposed ground.
                        float depth=thickness-layerHeight[z]-.5f*layerDepth[z];
                        int level=z==0 ? Cells : Mathf.Clamp(Mathf.RoundToInt(depth*Cells/thickness),1,Cells-1);
                        map.Mark(sample.floor,level,z==0 && sample.bedRadius<sea);
                    }
                }
            }
            MarkGardens(map);
            return map.Pack();
        }

        // Sparse runs of absolute densities support reliable retries and late join.
        internal void WriteBlock(BinaryWriter w,int id,bool network=false)
        {
            w.Write(id);
            if (id==ClimateRecord) { WriteClimate(w); return; }
            if (id==TreeRecord) { WriteTree(w); return; }
            if (IsBall(id)) { WriteBall(w,balls[id-BallRecord],network); return; }
            if (id<0) { WriteSoil(w,~id); return; }
            var field=edits[id].field;
            int i=0;
            while (i<Samples)
            {
                if (field[i]==intact[i]) { i++; continue; }
                int start=i++;
                while (i<Samples && field[i]!=intact[i]) i++;
                w.Write((ushort)start);
                w.Write((ushort)(i-start));
                for (int j=start;j<i;j++) w.Write(field[j]);
            }
            w.Write(ushort.MaxValue);
        }

        internal void ReadBlock(BinaryReader r,bool inspect=false)
        {
            int id=r.ReadInt32();
            if (id==ClimateRecord) { ReadClimate(r,inspect); return; }
            if (id==TreeRecord) { ReadTree(r); return; }
            if (IsBall(id)) { ReadBall(r,id-BallRecord,inspect); return; }
            if (id<0) { ReadSoil(r,~id,inspect); return; }
            if ((uint)id>=blocks.Length) throw new InvalidDataException();
            var field=Activate(id).field;
            // An absolute repair may restore intact samples when a fragment lands.
            Array.Copy(intact,field,Samples);
            int end=0;
            for (;;)
            {
                int start=r.ReadUInt16();
                if (start==ushort.MaxValue) break;
                int count=r.ReadUInt16();
                if (start<end || count==0 || start+count>Samples) throw new InvalidDataException();
                end=start+count;
                for (int i=start;i<end;i++) field[i]=r.ReadInt16();
            }
            if (Clear(id)) { Array.Fill(field,(short)-1); return; }
            Schedule(id);
            if (inspect) Inspect(id);
        }

        internal void UpgradeDepth()
        {
            Removed*=thickness/OriginalThickness;
            // Restored bases will settle on the rebuilt colliders. Start above
            // the new surface so even a stack on untouched snow can find it.
            foreach (var ball in balls)
                ball.foot+=ball.foot.normalized*(thickness-OriginalThickness);
        }

        internal double Removed { get=>removed; set=>removed=value; }

        public void Dispose()
        {
            root.SetActive(false);
            DisposeBalls();
            DisposeSoil();
            if (cliffs!=null) Object.Destroy(cliffs.mesh);
            foreach (var part in edits.Values) Object.Destroy(part.mesh);
            foreach (var page in pages) Object.Destroy(page.mesh);
            Object.Destroy(root);
            Object.Destroy(material);
        }
    }
}
