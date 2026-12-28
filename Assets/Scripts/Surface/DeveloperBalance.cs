#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.IO;
using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    // Session only. Never append these settings to CrewResearch.Write (world saves).
    internal sealed class DeveloperBalance
    {
        internal const int Speed=0, Reward=1, Count=2+4*3;
        internal const int Bytes=1+sizeof(uint)+Count*sizeof(ushort);
        internal static int Tool(FieldTool tool) => 2+3*(int)tool;
        internal readonly int[] Percent=new int[Count];
        internal bool Active;
        internal DeveloperBalance() => Array.Fill(Percent,100);
        internal float Factor(int i) => Percent[i]*.01f;
        internal static int Lower(int i) => i==Reward ? 0 : 25;
        internal static int Upper(int i) => i==Reward ? 1000 : i==Speed ? 300 : 500;
        internal bool Valid()
        {
            for(int i=0;i<Count;i++)
                if(Percent[i]<Lower(i) || Percent[i]>Upper(i) || !Active && Percent[i]!=100) return false;
            return true;
        }

        internal HeatTool Adjust(FieldTool tool,HeatTool basic)
        {
            int k=Tool(tool);
            return new HeatTool(Mathf.Min(4,basic.Radius*Factor(k)),basic.Reach*Factor(k+1),basic.Power*Factor(k+2));
        }

        internal void Write(BinaryWriter w,uint epoch)
        {
            w.Write(epoch);
            w.Write(Active);
            foreach(int n in Percent) w.Write((ushort)n);
        }

        internal static DeveloperBalance Read(BinaryReader reader,out uint epoch)
        {
            epoch=reader.ReadUInt32();
            var value=new DeveloperBalance{Active=reader.ReadBoolean()};
            for(int i=0;i<Count;i++) value.Percent[i]=reader.ReadUInt16();
            return value.Valid() ? value : null;
        }
    }

    internal sealed partial class CrewResearch
    {
        internal DeveloperBalance Tuning { get; private set; }=new();
        internal void SetTuning(DeveloperBalance value)
        {
            if(value.Active!=Tuning.Active || !value.Percent.AsSpan().SequenceEqual(Tuning.Percent)) Revision++;
            Tuning=value;
        }

        internal CrewResearch CopyForTest()
        {
            var copy=new CrewResearch {Science=Science,TotalMelted=TotalMelted,destination=destination};
            levels.CopyTo(copy.levels,0);
            return copy;
        }

        internal void Grant(int science,int tier)
        {
            Science=Mathf.Clamp(science,0,100000000);
            void Give(Research item,int n=1) => levels[(int)item]=(byte)Math.Max(Level(item),n);
            if(tier>=1)
            {
                Give(Research.Lance); Give(Research.Scanner); Give(Research.Water); Give(Research.Duo);
            }
            if(tier>=2)
            {
                Give(Research.Navigation,3); Give(Research.Transfer);
                Give(Research.ThermalFleet); Give(Research.SeederFleet); Give(Research.Climate);
            }
            if(tier>=3) Give(Research.Poles);
            if(tier>=4)
                for(int i=0;i<levels.Length;i++) levels[i]=(byte)Limit((Research)i);
            Revision++;
        }
    }

    internal sealed partial class ExpeditionLink
    {
        // A new climate can decrease progress. Rebuild both replicas from a fresh
        // scene instead of trying to reverse the monotonic ice and soil stream.
        internal uint TestEpoch { get; private set; }
        internal bool CanTune => Leader && arrived && (Target==Stage.Hub || Target==Stage.Planet && Running);
        internal bool Tune(DeveloperBalance value,int duration,int science,int tier)
        {
            if(!CanTune || !value.Active || !value.Valid() || duration<1 || duration>86400 ||
                tier<0 || tier>4 || tier>0 && Target!=Stage.Hub) return false;
            if(Running) deadline+=duration-Duration;
            int extra=Lab.Level(Research.Duration);
            Lab.SetTuning(value);
            Lab.Grant(science,tier);
            Duration=Math.Min(86400,duration+(Lab.Level(Research.Duration)-extra)*CrewResearch.ExtraSeconds);
            nextStatus=0;
            return true;
        }

        internal void ReplaceTestWorld(WorldSave snapshot)
        {
            if(!CanTune || Target!=Stage.Hub) throw new InvalidOperationException();
            Go(Stage.Hub);
            TestEpoch=Visit;
            Restore(snapshot);
        }
    }

    internal sealed partial class IceVolume
    {
        // Called only on a fresh instance. Use the same fans and mass units as the fleets.
        internal PlanetProgress TestClimate(float melt,float green)
        {
            MeasureLand();
            bool wasOpen=OpenWorld;
            OpenWorld=true;
            BuildFrontier(planet.Landing);
            OpenWorld=wasOpen;
            double thaw=0,kg=0;
            int covered=0;
            foreach(var (_,tile) in frontier)
            {
                bool seed=green>0 && (green>=1 || kg<green*dryTotal);
                if(!seed && melt<1 && thaw>=melt*totalVolume) break;
                thaw+=tileIce[tile];
                if(seed) kg+=dryCapacity[tile];
                RestoreBiome(tile,(byte)(seed ? 2 : 1));
                covered++;
            }
            removed=covered==bounds.Length ? totalVolume : Math.Min(totalVolume,thaw);
            automaticMass=kg;
            AddBiomass(kg);
            float fraction=dryTotal<=0 ? 0 : Mathf.Clamp01((float)(kg/dryTotal));
            planet.SetEquatorMelt(MeltFraction);
            planet.SetAtmosphere(fraction*100);
            return new PlanetProgress(GlobalMeltFraction,fraction*100,planet.BiomassKg,fraction);
        }
    }

    internal sealed partial class Expedition
    {
        private WorldSave checkpoint;
        private uint loadedEpoch;
        private (float melt,float green)? testClimate;
        internal int NaturalDuration => checkpoint==null ? Link.Duration :
            checkpoint.Duration+CrewResearch.ExtraSeconds*(Link.Lab.Level(Research.Duration)-checkpoint.Lab.Level(Research.Duration));
        internal bool CanTune => Link.CanTune && !Loading && !InFlight && surface!=null && session!=null && !session.Restoring;
        internal bool CanRestore => checkpoint!=null && CanTune && Link.Target==Stage.Hub;

        internal bool ApplyTest(DeveloperBalance settings,int secondsNext,int science,int tier)
        {
            if(!CanTune) return false;
            // Keep the last hub, even when testing starts halfway through a shift.
            var before=checkpoint ?? new WorldSave(Link.Lab.CopyForTest()){
                Shift=Link.Shift-(Link.Target==Stage.Planet ? 1 : 0),Duration=Link.Duration,
                Progress=Link.Progress,Globe=Link.GlobeMap,Ice=world
            };
            if(!Link.Tune(settings,secondsNext,science,tier)) return false;
            checkpoint=before;
            surface.Currency.SetAmount(Link.Lab.Science);
            SaveMessage="Тестовый мир   ·   Сохранение отключено";
            return true;
        }

        internal void LoadTest(float melt,float green,int tier)
        {
            if(Link.Target!=Stage.Hub || !(melt>=0 && melt<=1 && green>=0 && green<=1)) return;
            var settings=Link.Lab.Tuning;
            var draft=new DeveloperBalance {Active=true};
            settings.Percent.CopyTo(draft.Percent,0);
            if(!ApplyTest(draft,Link.Duration,Link.Lab.Science,tier)) return;
            testClimate=(melt,green);
            world=null;
            Link.ReplaceTestWorld(new WorldSave(Link.Lab){Shift=Link.Shift,Duration=Link.Duration});
        }

        internal void RestoreTest()
        {
            if(!CanRestore) return;
            world=checkpoint.Ice;
            Link.ReplaceTestWorld(checkpoint);
            checkpoint=null;
            testClimate=null;
            SaveMessage="Мир до эксперимента восстановлен";
        }

        private void PrepareTestSurface(Planet planet)
        {
            if(!Link.Leader || testClimate==null) return;
            var target=testClimate.Value;
            testClimate=null;
            var volume=planet.Ice.Volume;
            volume.OpenLatitudes(Link.Lab.Level(Research.Poles)>0);
            Link.Progress=volume.TestClimate(target.melt,target.green);
            Link.Lab.RestoreVolume((float)volume.Removed);
            session.Restoring=true;
            SaveIce();
            PlayLog.Event($"test climate melt={Link.Progress.Melted:F5} green={Link.Progress.Green:F5}");
        }
    }
}
#endif
