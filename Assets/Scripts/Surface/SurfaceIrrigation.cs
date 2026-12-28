using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Object=UnityEngine.Object;

namespace LittlePlanet.PlanetSystem
{
    internal sealed partial class PlanetIce
    {
        // Condensate is carried in the tool. Only the first visible hit can
        // receive a splash, including a floor below an intact cave roof.
        internal bool AimWater(Vector3 eye,Vector3 look,out Vector3 contact,out bool allowed,HeatTool tool)
        {
            var tr=planet.transform;
            var ray=new Ray(tr.TransformPoint(eye),tr.TransformDirection(look));
            bool ice=Physics.Raycast(ray,out var obstruction,tool.Reach,IceVolume.Mask,QueryTriggerInteraction.Ignore);
            allowed=false;
            if (!picker.Raycast(ray,out var floor,ice ? obstruction.distance : tool.Reach))
            {
                contact=ice ? tr.InverseTransformPoint(obstruction.point) : eye+look*tool.Reach;
                return ice;
            }
            contact=tr.InverseTransformPoint(floor.point);
            if (!InBelt(contact)) return true;
            // The polygonal ocean follows the terrain fan. The actual shoreline
            // is determined by the harmonic mean, not by a sphere at sea level.
            float water=planet.CurrentWaterRadius;
            if (water>0)
            {
                var b=floor.barycentricCoordinate;
                int i=3*floor.triangleIndex;
                float reciprocal=b.x/surface[triangles[i]].magnitude+
                    b.y/surface[triangles[i+1]].magnitude+b.z/surface[triangles[i+2]].magnitude;
                if (water*reciprocal>=1) return true;
            }
            allowed=true;
            return true;
        }

        internal bool Saturated(Vector3 contact) => Volume.Saturated(contact,out _);

        internal float Irrigate(Vector3 hit,float dt,HashSet<int> watered,HeatTool tool) =>
            Volume.Irrigate(hit,dt,watered,tool);
    }

    internal sealed partial class IceVolume
    {
        // A cell is a bounded resource shared by all crews and visits. The first
        // 42% is moss, the remaining 58% grows blades. No refill after burial.
        private const int SoilCount=Cells*Cells;
        private const float FullGrowthSeconds=1.7f, KilogramsPerSquareMetre=4f;
        private readonly Dictionary<int,Plot> gardens=new();
        private readonly Queue<int> pendingPlants=new();
        private readonly ushort[] soilBuffer=new ushort[SoilCount];
        private double kilograms;
        private bool weighing;

        private sealed class Plot
        {
            public readonly ushort[] cover=new ushort[SoilCount];
            public bool pending;
            public Mesh mesh;
            public GameObject root;
        }

        // On the bed the first interior layer is the one that can bury roots.
        // Check the signed density at the centre rather than the top of a column.
        private static bool Exposed(short[] field,int x,int y)
        {
            int k=Slab+x+y*Width;
            return field[k]+field[k+1]+field[k+Width]+field[k+Width+1]<0;
        }

        private static Vector3 Centre(in Quad q,int x,int y)
        {
            float u=(x+.5f)/Cells, v=(y+.5f)/Cells;
            return Vector3.LerpUnclamped(Vector3.LerpUnclamped(q.a.floor,q.d.floor,v),
                Vector3.LerpUnclamped(q.b.floor,q.c.floor,v),u);
        }

        // Project a point onto the original triangle's ocean datum. Every
        // interpolated axis still lies on that plane, including quad midpoints.
        private static Vector3 SeaNormal(in Quad q)
        {
            var n=Vector3.Cross(q.b.axis-q.a.axis,q.d.axis-q.a.axis);
            return n/Vector3.Dot(n,q.a.axis);
        }

        private short[] GroundField(int id) => Clear(id) ? openGround :
            edits.TryGetValue(id,out var part) ? part.field : null;

        internal bool Saturated(Vector3 contact,out bool lowland)
        {
            lowland=false;
            if (gardens.Count==0 && highWater<=0 && cleared==0) return false;
            float best=.45f*.45f;
            bool full=false;
            for (int tile=0;tile<bounds.Length;tile++)
            {
                if (bounds[tile].SqrDistance(contact)>best) continue;
                for (int id=offsets[tile];id<offsets[tile+1];id++)
                {
                    ref var q=ref blocks[id];
                    if (q.bounds.SqrDistance(contact)>best) continue;
                    var field=GroundField(id);
                    if (field==null) continue;
                    gardens.TryGetValue(id,out var plot);
                    for (int y=0;y<Cells;y++)
                    for (int x=0;x<Cells;x++)
                    {
                        if (!Exposed(field,x,y)) continue;
                        var point=Centre(q,x,y);
                        float distance=(point-contact).sqrMagnitude;
                        if (distance>=best) continue;
                        best=distance;
                        lowland=highWater>0 && Vector3.Dot(point,SeaNormal(q))<=highWater;
                        full=Planted(id) || plot!=null && plot.cover[y*Cells+x]==ushort.MaxValue;
                    }
                }
            }
            return full;
        }

        internal float Irrigate(Vector3 hit,float dt,HashSet<int> watered,HeatTool tool)
        {
            if (!(dt>0 && tool.Power>0 && tool.Radius>0) || !OpenWorld && Mathf.Abs(hit.normalized.y)>latitude) return 0;
            float radius2=tool.Radius*tool.Radius;
            float dose=ushort.MaxValue*Mathf.Min(1,dt*tool.Power/FullGrowthSeconds);
            float sea=planet.CurrentWaterRadius;
            var tr=planet.transform;
            var origin=tr.TransformPoint(hit+hit.normalized*.08f);
            double grown=0;
            int candidate=-1,cell=0;
            float nearest=radius2*.42f;
            for (int tile=0;tile<bounds.Length;tile++)
            {
                if (bounds[tile].SqrDistance(hit)>radius2) continue;
                for (int id=offsets[tile];id<offsets[tile+1];id++)
                {
                    ref var q=ref blocks[id];
                    if (q.bounds.SqrDistance(hit)>radius2) continue;
                    var field=GroundField(id);
                    if (field==null) continue;
                    gardens.TryGetValue(id,out var plot);
                    Vector3 normal=sea>0 || (seedBlock<0 && highWater>0) ? SeaNormal(q) : default;
                    int gained=0;
                    for (int y=0;y<Cells;y++)
                    for (int x=0;x<Cells;x++)
                    {
                        int index=y*Cells+x;
                        int old=Planted(id) ? ushort.MaxValue : plot==null ? 0 : plot.cover[index];
                        if ((old==ushort.MaxValue && seedBlock>=0) || !Exposed(field,x,y)) continue;
                        var centre=Centre(q,x,y);
                        float d2=(centre-hit).sqrMagnitude;
                        if (d2>=radius2 || !OpenWorld && Mathf.Abs(centre.normalized.y)>latitude ||
                            (sea>0 && Vector3.Dot(centre,normal)<=sea)) continue;
                        // Splash cannot jump a standing wall or penetrate a thin partition.
                        var target=tr.TransformPoint(centre+centre.normalized*.08f);
                        if (Physics.Linecast(origin,target,Mask,QueryTriggerInteraction.Ignore)) continue;
                        float falloff=1-.5f*Mathf.SmoothStep(0,1,(d2/radius2-.42f)/.58f);
                        int amount=Math.Min(ushort.MaxValue-old,Mathf.RoundToInt(dose*falloff));
                        // Aim can be just beneath the lip of a crater. Pick the closest
                        // clear cell in the strong part of the spray, even on legacy turf.
                        if (seedBlock<0 && d2<nearest && old+amount>=SproutThreshold*ushort.MaxValue &&
                            (highWater<=0 || Vector3.Dot(centre,normal)>highWater) &&
                            OpenSky(field,index) && RoomForCrown(centre))
                        {
                            candidate=id;
                            cell=index;
                            nearest=d2;
                        }
                        if (amount<=0) continue;
                        if (plot==null) gardens[id]=plot=new Plot();
                        plot.cover[index]=(ushort)(old+amount);
                        gained+=amount;
                    }
                    if (gained==0) continue;
                    grown+=Yield(id,gained);
                    watered.Add(~id);
                    QueueSoil(id,plot);
                }
            }
            if (grown>0) AddBiomass(grown);
            WaterTree(hit,dt,tool,watered,candidate,cell);
            return (float)grown;
        }

        private double Yield(int id,int units) =>
            units*(double)blocks[id].area*KilogramsPerSquareMetre/(SoilCount*ushort.MaxValue);

        private void AddBiomass(double delta)
        {
            // Preserve fractions when the accumulated world mass is large.
            if (!weighing) { kilograms=planet.BiomassKg; weighing=true; }
            kilograms+=delta;
            planet.BiomassKg=(float)kilograms;
        }

        private void QueueSoil(int id,Plot plot)
        {
            if (plot.pending) return;
            plot.pending=true;
            pendingPlants.Enqueue(id);
        }

        // Absolute sparse records share the reliable ice stream and its final
        // landing fence. The fallback after a stalled send is the same snapshot,
        // not a second dose. Previous worlds have only nonnegative density IDs.
        private void WriteSoil(BinaryWriter writer,int id)
        {
            var cover=gardens[id].cover;
            for (int i=0;i<SoilCount;)
            {
                if (cover[i]==0) { i++; continue; }
                int start=i++;
                while (i<SoilCount && cover[i]!=0) i++;
                writer.Write((byte)start);
                writer.Write((byte)(i-start));
                for (int j=start;j<i;j++) writer.Write(cover[j]);
            }
            writer.Write(byte.MaxValue);
        }

        private void ReadSoil(BinaryReader reader,int id,bool restoring)
        {
            if ((uint)id>=blocks.Length) throw new InvalidDataException();
            Array.Clear(soilBuffer,0,SoilCount);
            int end=0;
            for (;;)
            {
                int start=reader.ReadByte();
                if (start==byte.MaxValue) break;
                int count=reader.ReadByte();
                if (start<end || count==0 || start+count>SoilCount) throw new InvalidDataException();
                end=start+count;
                for (int i=start;i<end;i++) soilBuffer[i]=reader.ReadUInt16();
            }
            if (end==0) throw new InvalidDataException();
            if (!gardens.TryGetValue(id,out var plot)) gardens[id]=plot=new Plot();
            int gained=0;
            for (int i=0;i<SoilCount;i++)
            {
                if (plot.cover[i]>=soilBuffer[i]) continue;
                gained+=soilBuffer[i]-plot.cover[i];
                plot.cover[i]=soilBuffer[i];
            }
            if (gained<=0) return;
            // Expedition.Attach has already restored the saved total. A guest
            // instead reconstructs it from the host's authoritative cell deltas.
            if (!restoring) AddBiomass(Yield(id,gained));
            QueueSoil(id,plot);
        }

        internal void ResetIrrigation()
        {
            DisposeSoil();
            planet.BiomassKg=0;
            kilograms=0;
            automaticMass=0;
            weighing=false;
        }

        private void DisposeSoil()
        {
            ResetTree();
            foreach (var plot in gardens.Values)
            {
                if (plot.root!=null) { plot.root.SetActive(false); Object.Destroy(plot.root); }
                if (plot.mesh!=null) Object.Destroy(plot.mesh);
            }
            if (plants!=null) Object.Destroy(plants);
            plants=null;
            gardens.Clear();
            pendingPlants.Clear();
        }
    }
}
