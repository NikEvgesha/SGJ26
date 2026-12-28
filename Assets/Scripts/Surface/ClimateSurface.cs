using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    // A drone finishes a whole terrain fan at a time. Cleared fans share one
    // empty field. They never allocate thousands of marching-cubes colliders.
    internal sealed partial class IceVolume
    {
        internal const int ClimateRecord=int.MinValue+1;
        internal event Action ClimateChanged;
        private byte[] biomes; // 0 local edits only, 1 fully thawed, 2 all dry soil saturated
        private int[] owners;
        private int painted,cleared;
        private double carriedHeat,carriedWater,automaticMass;
        private double[] dryCapacity,tileIce;
        private double dryTotal;
        private bool refreshClimate;
        private readonly List<(float cost,int tile)> frontier=new();
        private readonly short[] openGround=new short[Samples];
        internal bool OpenWorld {get;private set;}
        internal bool Clear(int id) => biomes!=null && biomes[owners[id]]>0;
        internal bool Planted(int id) => biomes!=null && biomes[owners[id]]==2;
        internal int ClearedTiles=>cleared;
        internal int PlantedTiles=>painted;
        internal double Capacity { get { MeasureLand(); return dryTotal; } }

        internal void OpenLatitudes(bool value)
        {
            OpenWorld=value;
            material.SetFloat("_Latitude",value ? 1.01f : latitude);
        }

        private void InitializeClimate()
        {
            if (biomes!=null) return;
            biomes=new byte[bounds.Length];
            owners=new int[blocks.Length];
            Array.Fill(openGround,(short)-1);
            for(int tile=0;tile<bounds.Length;tile++)
                for(int id=offsets[tile];id<offsets[tile+1];id++) owners[id]=tile;
        }

        // Use the same polygonal sea and centre test as Irrigate. Test individual
        // cells only on the shore. On wholly dry or wet quads the four corners
        // bound every bilinear interpolation.
        private void MeasureLand()
        {
            if(dryCapacity!=null) return;
            InitializeClimate();
            dryCapacity=new double[bounds.Length];
            tileIce=new double[bounds.Length];
            for(int id=0;id<blocks.Length;id++)
            {
                ref var q=ref blocks[id];
                int tile=owners[id];
                tileIce[tile]+=(double)q.area*thickness;
                var n=SeaNormal(q);
                int count=0;
                if(Vector3.Dot(q.a.floor,n)>highWater) count++;
                if(Vector3.Dot(q.b.floor,n)>highWater) count++;
                if(Vector3.Dot(q.c.floor,n)>highWater) count++;
                if(Vector3.Dot(q.d.floor,n)>highWater) count++;
                if(count==0) continue;
                int dry=SoilCount;
                if(count<4)
                {
                    dry=0;
                    for(int y=0;y<Cells;y++)
                    for(int x=0;x<Cells;x++)
                        if(Vector3.Dot(Centre(q,x,y),n)>highWater) dry++;
                }
                double kg=Yield(id,dry*ushort.MaxValue);
                dryCapacity[tile]+=kg;
                dryTotal+=kg;
            }
        }

        private double ManualDry(int id,Plot plot)
        {
            ref var q=ref blocks[id];
            var normal=SeaNormal(q);
            int dose=0;
            for(int j=0;j<SoilCount;j++)
                if(plot.cover[j]>0 && Vector3.Dot(Centre(q,j%Cells,j/Cells),normal)>highWater)
                    dose+=plot.cover[j];
            return Yield(id,dose);
        }

        internal double DryMass()
        {
            MeasureLand();
            double mass=0;
            for(int t=0;t<biomes.Length;t++) if(biomes[t]==2) mass+=dryCapacity[t];
            foreach(var pair in gardens)
                if(!Planted(pair.Key)) mass+=ManualDry(pair.Key,pair.Value);
            return mass;
        }

        private double Unthawed(int tile)
        {
            double left=tileIce[tile];
            for(int id=offsets[tile];id<offsets[tile+1];id++)
            {
                if(!edits.TryGetValue(id,out var part)) continue;
                double weight=0;
                for(int j=Slab;j<Samples-Slab;j++) if(part.field[j]<0)
                {
                    int x=j%Width,y=j%Slab/Width;
                    weight+=layerDepth[j/Slab]*(x==0 || x==Cells ? 1 : 2)*(y==0 || y==Cells ? 1 : 2);
                }
                left-=weight*blocks[id].area/(4*Cells*Cells);
            }
            return Math.Max(0,left);
        }

        private double Unplanted(int tile)
        {
            double kg=dryCapacity[tile];
            for(int id=offsets[tile];id<offsets[tile+1];id++)
                if(gardens.TryGetValue(id,out var plot)) kg-=ManualDry(id,plot);
            return Math.Max(0,kg);
        }

        internal void RestoreBiome(int tile,byte state)
        {
            InitializeClimate();
            if((uint)tile>=biomes.Length || state>2) throw new InvalidDataException();
            byte old=biomes[tile];
            if(old>=state) return;
            biomes[tile]=state;
            refreshClimate=true;
            if(old==0) { cleared++; cliffsDirty=true; }
            if(state==2)
            {
                painted++;
                planet.PaintBiome(tile);
            }
            for(int id=offsets[tile];id<offsets[tile+1];id++)
            {
                if(old==0)
                {
                    dirtyPages.Add(id/PageSize);
                    if(edits.TryGetValue(id,out var part))
                    {
                        Array.Fill(part.field,(short)-1);
                        if(part.mesh!=null)
                        {
                            part.renderer.enabled=false;
                            part.collider.sharedMesh=null;
                            part.mesh.Clear();
                        }
                    }
                }
                if(gardens.TryGetValue(id,out var soil))
                {
                    if(state==2 && soil.root!=null) soil.root.SetActive(false);
                    else if(state==1) QueueSoil(id,soil);
                }
            }
        }

        private void BuildFrontier(Vector3 origin)
        {
            frontier.Clear();
            for(int t=0;t<biomes.Length;t++)
            {
                if(biomes[t]==2) continue;
                Vector3 up=blocks[offsets[t]].a.floor.normalized;
                if(!OpenWorld && Mathf.Abs(up.y)>latitude) continue;
                frontier.Add(((origin-up).sqrMagnitude,t));
            }
            frontier.Sort();
        }

        internal PlanetProgress AdvanceClimate(ExpeditionLink link,int players)
        {
            var lab=link.Lab;
            double thaw=0,growthKg=0;
            int science=0;
            if(lab.Level(Research.ThermalFleet)>0 && !link.Progress.Complete)
            {
                MeasureLand();
                BuildFrontier(planet.Landing);
                double team=ClimatePlan.Team(players)*(ClimatePlan.Active(link) ? 1+.01*ClimatePlan.ManualBoost : 1);
                double heat=ClimatePlan.Output(link,Research.ThermalFleet)*team;
                double seeds=ClimatePlan.Output(link,Research.SeederFleet)*team;
                carriedHeat+=heat;
                carriedWater+=seeds;
                foreach(var (_,t) in frontier)
                {
                    if(biomes[t]!=0) continue;
                    double left=Unthawed(t);
                    if(left>carriedHeat) break;
                    carriedHeat-=left;
                    thaw+=left;
                    RestoreBiome(t,1);
                }
                foreach(var (_,t) in frontier)
                {
                    if(biomes[t]!=1) continue;
                    double left=Unplanted(t);
                    if(left>carriedWater || (seeds==0 && left>0)) break;
                    carriedWater-=left;
                    growthKg+=left;
                    RestoreBiome(t,2);
                }
                // Carry at most the cost of one large fan, never stockpile
                // hundreds of shifts while the next latitude is locked.
                carriedHeat=Math.Min(carriedHeat,Math.Max(heat,1000));
                carriedWater=Math.Min(carriedWater,Math.Max(seeds,2000));
                removed=cleared==bounds.Length ? totalVolume : Math.Min(totalVolume,removed+thaw);
                if(growthKg>0)
                {
                    automaticMass+=growthKg;
                    AddBiomass(growthKg);
                }
                // Survey stipend continues on a cleared belt, so a late ship
                // upgrade cannot strand a crew without work or science.
                science=lab.ScaledReward(25+Mathf.RoundToInt(2*Mathf.Sqrt((float)(thaw+growthKg*.5))));
                lab.ApplyFleet((float)removed,science);
                planet.Currency.SetAmount(lab.Science);
                PublishChanges();
                planet.SetEquatorMelt(MeltFraction);
                ClimateChanged?.Invoke();
            }
            double dry=planet.BiomassKg>0 || cleared>0 ? DryMass() : 0;
            float green=painted==bounds.Length ? 1 : dryTotal>0 ?
                Mathf.Min(.999999f,(float)(dry/dryTotal)) : 0;
            float air=green*100;
            planet.SetAtmosphere(air);
            return new PlanetProgress(GlobalMeltFraction,air,planet.BiomassKg,green,(float)thaw,(float)growthKg,science);
        }

        private void WriteClimate(BinaryWriter w)
        {
            w.Write(carriedHeat);
            w.Write(carriedWater);
            w.Write(automaticMass);
            w.Write((ushort)biomes.Length);
            w.Write(biomes);
        }

        private void ReadClimate(BinaryReader r,bool restoring)
        {
            double heat=r.ReadDouble(),water=r.ReadDouble(),kg=r.ReadDouble();
            int count=r.ReadUInt16();
            if(count!=bounds.Length || !(heat>=0 && heat<1e6 && water>=0 && water<1e6 && kg>=0 && kg<1e9))
                throw new InvalidDataException();
            var states=r.ReadBytes(count);
            if(states.Length!=count || Array.Exists(states,s=>s>2)) throw new InvalidDataException();
            InitializeClimate();
            for(int t=0;t<count;t++) RestoreBiome(t,states[t]);
            if(!restoring && kg>automaticMass) AddBiomass(kg-automaticMass);
            automaticMass=Math.Max(automaticMass,kg);
            carriedHeat=heat;
            carriedWater=water;
        }

        private void MarkClimate(OrbitalMelt map)
        {
            if(cleared==0) return;
            float sea=planet.CurrentWaterRadius;
            for(int t=0;t<biomes.Length;t++)
            {
                if(biomes[t]==0) continue;
                for(int id=offsets[t];id<offsets[t+1];id++)
                {
                    ref var q=ref blocks[id];
                    var normal=SeaNormal(q);
                    for(int y=0;y<Cells;y+=3)
                    for(int x=0;x<Cells;x+=3)
                    {
                        var point=Centre(q,x,y);
                        bool wet=sea>0 && Vector3.Dot(point,normal)<=sea;
                        if(!wet && biomes[t]==2) map.MarkGreen(point,false);
                        else map.Mark(point,Cells,wet);
                    }
                }
            }
        }
    }
}
