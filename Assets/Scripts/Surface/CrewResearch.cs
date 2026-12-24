using System;
using System.IO;
using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    internal enum Research : byte
    {
        BurnerRadius, BurnerReach, BurnerPower, LanceRadius, LanceReach, LancePower,
        Duration, Sprint, Bonus, Lance, Scanner, ScanRadius
    }

    internal readonly struct HeatTool
    {
        internal readonly float Radius, Reach, Power;
        internal HeatTool(float radius,float reach,float power)
        {
            Radius=radius;
            Reach=reach;
            Power=power;
        }
    }

    // One session-wide wallet. The host resolves a shift before publishing End.
    internal sealed class CrewResearch
    {
        private static readonly int[] Prices={3,3,4,12,10,14,8,5,6,35,50,12};
        private readonly byte[] levels=new byte[Prices.Length];
        private double startIce;
        private float startBiomass;
        internal int Science { get; private set; }
        internal float Melted { get; private set; }
        internal float Grown { get; private set; }
        internal int BaseReward { get; private set; }
        internal int BonusReward { get; private set; }
        internal int Revision { get; private set; }
        internal bool HasLance => Level(Research.Lance)>0;
        internal bool HasScanner => Level(Research.Scanner)>0;
        internal int BonusPercent => (int)Value(Research.Bonus);
        internal float SprintFactor => 1+Value(Research.Sprint)/100;
        internal const int ExtraSeconds=10;
        internal int Level(Research item) => levels[(int)item];
        internal static int Limit(Research item) => item is Research.Lance or Research.Scanner ? 1 : 5;
        internal int Price(Research item) => Prices[(int)item]<<Level(item);

        // The shop preview and the simulation use the same per-level values.
        internal float Value(Research item,int offset=0)
        {
            int n=Level(item)+offset;
            return item switch
            {
                Research.BurnerRadius=>.28f+.06f*n,
                Research.BurnerReach=>2.15f+.45f*n,
                Research.BurnerPower=>65+15*n,
                Research.LanceRadius=>.81f+.1f*n,
                Research.LanceReach=>3.8f+.65f*n,
                Research.LancePower=>100+25*n,
                Research.Sprint=>12*n,
                Research.Bonus=>20*n,
                Research.ScanRadius=>12+6*n,
                _=>0
            };
        }

        internal HeatTool Tool(bool lance) => lance && HasLance
            ? new HeatTool(Value(Research.LanceRadius),Value(Research.LanceReach),Value(Research.LancePower)/100)
            : new HeatTool(Value(Research.BurnerRadius),Value(Research.BurnerReach),Value(Research.BurnerPower)/100);

        internal bool CanBuy(Research item)
        {
            if ((int)item>=levels.Length || Level(item)>=Limit(item)) return false;
            if (item>=Research.LanceRadius && item<=Research.LancePower && !HasLance) return false;
            if (item==Research.ScanRadius && !HasScanner) return false;
            return Science>=Price(item);
        }

        internal bool Buy(Research item,int expectedLevel)
        {
            if (!CanBuy(item) || expectedLevel!=Level(item)) return false;
            Science-=Price(item);
            levels[(int)item]++;
            Revision++;
            return true;
        }

        internal void Begin(Planet planet)
        {
            startIce=planet.Ice.Volume.Removed;
            startBiomass=planet.BiomassKg;
            planet.Currency.SetAmount(Science);
        }

        internal void Settle(Planet planet)
        {
            Melted=(float)Math.Max(0,planet.Ice.Volume.Removed-startIce);
            Grown=Mathf.Max(0,planet.BiomassKg-startBiomass);
            float points=10*Melted+Grown;
            BaseReward=points>0 ? Mathf.Max(1,Mathf.RoundToInt(points)) : 0;
            BonusReward=Mathf.RoundToInt(BaseReward*(BonusPercent/100f));
            Science+=BaseReward+BonusReward;
            planet.Currency.SetAmount(Science);
            Revision++;
        }

        internal void Write(BinaryWriter writer,bool end)
        {
            writer.Write(Science);
            writer.Write(levels);
            if (!end) return;
            writer.Write(Melted);
            writer.Write(Grown);
            writer.Write(BaseReward);
            writer.Write(BonusReward);
        }

        internal static int Bytes(bool end) => sizeof(int)+Prices.Length+(end ? 16 : 0);

        internal bool Read(BinaryReader reader,bool end)
        {
            int balance=reader.ReadInt32();
            byte[] incoming=reader.ReadBytes(levels.Length);
            if (balance<0 || incoming.Length!=levels.Length) return false;
            for (int i=0;i<levels.Length;i++)
                if (incoming[i]>Limit((Research)i)) return false;
            if (end)
            {
                float ice=reader.ReadSingle(), biomass=reader.ReadSingle();
                int reward=reader.ReadInt32(), extra=reader.ReadInt32();
                if (!(ice>=0 && ice<float.MaxValue && biomass>=0 && biomass<float.MaxValue) ||
                    reward<0 || extra<0 || (long)reward+extra>balance) return false;
                Melted=ice;
                Grown=biomass;
                BaseReward=reward;
                BonusReward=extra;
            }
            if (Science!=balance || !levels.AsSpan().SequenceEqual(incoming)) Revision++;
            Science=balance;
            incoming.CopyTo(levels,0);
            return true;
        }
    }
}
