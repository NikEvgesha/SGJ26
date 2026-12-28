using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    internal sealed partial class IceVolume
    {
        // One shared pioneer per world. Store its anchor in the same coordinates
        // as the soil, never in camera space or the order of network arrival.
        private const int TreeRecord=int.MinValue;
        private const float SproutThreshold=.42f, BloomSeconds=2.5f;
        private int seedBlock=-1, seedCell;
        private ushort growth;
        private GardenTreeView tree;

        internal float TreeProgress => growth/(float)ushort.MaxValue;

        private static bool OpenSky(short[] field,int cell)
        {
            int i=cell%Cells+cell/Cells*Width;
            for (int z=1;z<=Cells;z++)
            {
                i+=Slab;
                if (field[i]+field[i+1]+field[i+Width]+field[i+Width+1]>=0) return false;
            }
            return true;
        }

        private bool Sunlit(int id,int cell,Vector3 point)
        {
            float sea=planet.CurrentWaterRadius;
            return GroundField(id) is { } field && OpenSky(field,cell)
                && (sea<=0 || Vector3.Dot(point,SeaNormal(blocks[id]))>sea);
        }

        internal bool TryGetTree(out Vector3 foot)
        {
            foot=default;
            if (seedBlock<0 || !Planted(seedBlock) && (!gardens.TryGetValue(seedBlock,out var soil) ||
                soil.cover[seedCell]<SproutThreshold*ushort.MaxValue)) return false;
            foot=Centre(blocks[seedBlock],seedCell%Cells,seedCell/Cells);
            return Sunlit(seedBlock,seedCell,foot);
        }

        internal bool NearShuttle(Vector3 point)
        {
            // Keep every possible landing footprint free, even before the crew buys navigation.
            if (!planet.OnSurface) return false;
            var sites=planet.Sites;
            Vector3 normal=point.normalized;
            for (int i=0;i<sites.Count;i++)
            {
                var pad=LandingSites.PadNormal(sites.Normal(i),sites.Forward(i),planet.Radius);
                if ((normal-pad).sqrMagnitude*planet.Radius*planet.Radius<2.6f*2.6f) return true;
            }
            return false;
        }

        private bool RoomForCrown(Vector3 point)
        {
            // Keep the planting site clear of the shuttle, even on an old save.
            var up=point.normalized;
            if (NearShuttle(point)) return false;
            var tr=planet.transform;
            return !Physics.CheckCapsule(tr.TransformPoint(point+up*.77f),
                tr.TransformPoint(point+up*1.18f),.66f,Mask,QueryTriggerInteraction.Ignore);
        }

        // Only the host irrigates. A second player can continue the same seed,
        // including after the grass is saturated. Bloom awards no additional kg.
        private void WaterTree(Vector3 hit,float dt,HeatTool tool,HashSet<int> updates,int block,int cell)
        {
            if (growth==ushort.MaxValue) return;
            if (seedBlock<0)
            {
                if (block<0) return;
                seedBlock=block;
                seedCell=cell;
            }
            else
            {
                if (!TryGetTree(out var root) || (root-hit).sqrMagnitude>tool.Radius*tool.Radius) return;
                if (Physics.Linecast(planet.transform.TransformPoint(hit+hit.normalized*.08f),
                    planet.transform.TransformPoint(root+root.normalized*.08f),Mask,QueryTriggerInteraction.Ignore)) return;
            }
            int step=Mathf.Max(1,Mathf.RoundToInt(ushort.MaxValue*Mathf.Min(1,dt*tool.Power/BloomSeconds)));
            growth=(ushort)Math.Min(ushort.MaxValue,growth+step);
            updates.Add(TreeRecord);
        }

        private void DrawTree()
        {
            if (TryGetTree(out var foot))
            {
                tree??=new GardenTreeView(root.transform);
                tree.Show(foot,TreeProgress);
            }
            else if (tree!=null)
            {
                tree.Dispose();
                tree=null;
            }
        }

        private void ResetTree()
        {
            tree?.Dispose();
            tree=null;
            growth=0;
            seedBlock=-1;
            seedCell=0;
        }

        private void WriteTree(BinaryWriter writer)
        {
            writer.Write(seedBlock);
            writer.Write((byte)seedCell);
            writer.Write(growth);
        }

        private void ReadTree(BinaryReader reader)
        {
            int id=reader.ReadInt32();
            int cell=reader.ReadByte();
            ushort value=reader.ReadUInt16();
            if ((uint)id>=blocks.Length || cell>=SoilCount || value==0 ||
                (seedBlock>=0 && (seedBlock!=id || seedCell!=cell))) throw new InvalidDataException();
            // Chunks can be retransmitted or arrive before their matching soil.
            // Defer visibility to FlushSoil and never roll back a newer stage.
            seedBlock=id;
            seedCell=cell;
            if (growth<value) growth=value;
        }

        private void MarkGardens(OrbitalMelt map)
        {
            if (growth==ushort.MaxValue && TryGetTree(out var foot)) map.MarkGreen(foot,true);
            foreach (var pair in gardens)
            {
                int id=pair.Key;
                if (Planted(id) || GroundField(id) is not { } field) continue;
                ref var q=ref blocks[id];
                float sea=planet.CurrentWaterRadius;
                Vector3 normal=sea>0 ? SeaNormal(q) : default;
                for (int i=0;i<SoilCount;i++)
                {
                    if (pair.Value.cover[i]<SproutThreshold*ushort.MaxValue || !OpenSky(field,i)) continue;
                    Vector3 p=Centre(q,i%Cells,i/Cells);
                    if (sea>0 && Vector3.Dot(p,normal)<=sea) continue;
                    map.MarkGreen(p,id==seedBlock && i==seedCell && growth==ushort.MaxValue);
                }
            }
        }
    }
}
