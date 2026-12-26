using System;
using System.IO;
using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    internal enum FieldTool : byte { Burner, Lance, Water, Duo }

    internal enum Research : byte
    {
        // The first twelve slots are also the on-disk order in version 1.
        BurnerRadius, BurnerReach, BurnerPower, LanceRadius, LanceReach, LancePower,
        Duration, Sprint, Bonus, Lance, Scanner, ScanRadius,
        Water, WaterRadius, WaterReach, WaterPower, Duo, DuoRadius, DuoReach, DuoPower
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
        internal const float WaterThreshold=40; // cumulative cubic metres
        internal const float DuoThreshold=48; // cumulative kg
        // Base prices follow the stable on-disk Research order. Stat prices double per rank.
        private static readonly int[] Prices={
            8,7,9,  32,24,36,   // burner, lance
            48,22,50, 100,90,35, // crew, lance licence, scanner
            300,30,24,34, 900,100,85,120 // irrigation, combined tool
        };
        private readonly byte[] levels=new byte[Prices.Length];
        private double startIce;
        private float startBiomass;
        internal int Science { get; private set; }
        internal float Melted { get; private set; }
        internal float TotalMelted { get; private set; }
        internal float Grown { get; private set; }
        internal int BaseReward { get; private set; }
        internal int BonusReward { get; private set; }
        internal int Revision { get; private set; }
        internal bool HasLance => Level(Research.Lance)>0;
        internal bool HasWater => Level(Research.Water)>0;
        internal bool HasDuo => Level(Research.Duo)>0;
        internal FieldTool DefaultTool => HasDuo ? FieldTool.Duo : HasLance ? FieldTool.Lance : FieldTool.Burner;
        internal bool HasTool(FieldTool tool) => tool switch
        {
            FieldTool.Burner=>true, FieldTool.Lance=>HasLance, FieldTool.Water=>HasWater,
            FieldTool.Duo=>HasDuo, _=>false
        };
        internal bool HasScanner => Level(Research.Scanner)>0;
        internal int BonusPercent => (int)Value(Research.Bonus);
        internal float SprintFactor => 1+Value(Research.Sprint)/100;
        internal const int ExtraSeconds=10;
        internal int Level(Research item) => levels[(int)item];
        internal static int Limit(Research item) =>
            item is Research.Lance or Research.Scanner or Research.Water or Research.Duo ? 1 : 5;
        internal int Price(Research item) => Prices[(int)item]<<Level(item);

        // The shop preview and the simulation use the same per-level values.
        internal float Value(Research item,int offset=0,bool water=false)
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
                Research.WaterRadius=>.7f+.1f*n,
                Research.WaterReach=>4.2f+.6f*n,
                Research.WaterPower=>100+20*n,
                // Duo retains all upgrades to both tools, including later purchases.
                Research.DuoRadius=>Value(water ? Research.WaterRadius : Research.LanceRadius)+.08f*n,
                Research.DuoReach=>Value(water ? Research.WaterReach : Research.LanceReach)+.4f*n,
                Research.DuoPower=>Value(water ? Research.WaterPower : Research.LancePower)+15*n,
                Research.Sprint=>12*n,
                Research.Bonus=>20*n,
                Research.ScanRadius=>12+6*n,
                _=>0
            };
        }

        private static Research Radius(FieldTool tool) => tool switch
        {
            FieldTool.Lance=>Research.LanceRadius, FieldTool.Water=>Research.WaterRadius,
            FieldTool.Duo=>Research.DuoRadius, _=>Research.BurnerRadius
        };
        internal int Rank(FieldTool tool)
        {
            if (!HasTool(tool)) return 0;
            var first=Radius(tool);
            int n=Level(first)+Level(first+1)+Level(first+2);
            return (n+4)/5;
        }
        internal HeatTool Tool(bool lance) => Tool(lance ? FieldTool.Lance : FieldTool.Burner);
        internal HeatTool Tool(FieldTool tool,bool water=false)
        {
            var first=Radius(HasTool(tool) ? tool : FieldTool.Burner);
            return new HeatTool(Value(first,water:water),Value(first+1,water:water),Value(first+2,water:water)/100);
        }

        // A retained licence only needs its original prerequisites. A v2 world
        // may have bought Water at 8 m³ and Duo at 20 m³ before planting anything.
        private static bool ValidInventory(Research item,byte[] inventory,float volume)
        {
            bool Has(Research key)=>inventory[(int)key]>0;
            return item switch
            {
                Research.LanceRadius or Research.LanceReach or Research.LancePower=>Has(Research.Lance),
                Research.ScanRadius=>Has(Research.Scanner),
                Research.Water=>volume>=8,
                Research.WaterRadius or Research.WaterReach or Research.WaterPower=>Has(Research.Water),
                Research.Duo=>Has(Research.Water) && Has(Research.Lance),
                Research.DuoRadius or Research.DuoReach or Research.DuoPower=>Has(Research.Duo),
                _=>(int)item<inventory.Length
            };
        }

        internal bool RequirementsMet(Research item,float biomass=0) => item switch
        {
            Research.Water=>TotalMelted>=WaterThreshold,
            // The licence can also come from a world that bought Water at the old threshold.
            Research.Duo=>HasWater && HasLance && biomass>=DuoThreshold,
            _=>ValidInventory(item,levels,TotalMelted)
        };

        internal bool CanBuy(Research item,float biomass=0) =>
            RequirementsMet(item,biomass) && Level(item)<Limit(item) && Science>=Price(item);

        internal bool Buy(Research item,int expectedLevel,float biomass=0)
        {
            if (!CanBuy(item,biomass) || expectedLevel!=Level(item)) return false;
            Science-=Price(item);
            levels[(int)item]++;
            Revision++;
            return true;
        }

        // The flight board offers specific early investments between tool unlocks.
        // Once these are bought it is intentional to show a saving goal.
        internal Research? Recommended(float biomass)
        {
            if (HasDuo) return null;
            if (!HasLance)
            {
                if (CanBuy(Research.Lance)) return Research.Lance;
                return Level(Research.BurnerRadius)==0 && CanBuy(Research.BurnerRadius) ? Research.BurnerRadius : null;
            }
            if (!HasWater)
            {
                if (CanBuy(Research.Water)) return Research.Water;
                if (Level(Research.Bonus)==0 && CanBuy(Research.Bonus)) return Research.Bonus;
                return Level(Research.LanceRadius)==0 && CanBuy(Research.LanceRadius) ? Research.LanceRadius : null;
            }
            if (CanBuy(Research.Duo,biomass)) return Research.Duo;
            if (Level(Research.WaterRadius)==0 && CanBuy(Research.WaterRadius)) return Research.WaterRadius;
            return Level(Research.Bonus)<2 && CanBuy(Research.Bonus) ? Research.Bonus : null;
        }

        // The landing site is mostly bare by now. Help the crew reach intact ice,
        // then keep the scanner price in reserve once liquid water appears.
        private static readonly Research[] SurveyKit={
            Research.DuoRadius,Research.Duration,Research.LancePower,
            Research.DuoReach,Research.Sprint,Research.LanceReach
        };
        private static readonly Research[] SurveyRanks={
            Research.LanceRadius,Research.DuoPower,Research.LanceReach,
            Research.LancePower,Research.DuoReach,Research.DuoRadius
        };
        internal Research? SurveyUpgrade(bool waterAvailable)
        {
            if (!HasDuo || HasScanner) return null;
            if (waterAvailable) return CanBuy(Research.Scanner) ? Research.Scanner : null;
            foreach (var item in SurveyKit)
                if (Level(item)==0 && CanBuy(item)) return item;
            // Keep the next licence affordable while developing both modes.
            int budget=Science-Price(Research.Scanner);
            for (int rank=0;rank<Limit(Research.DuoRadius);rank++)
                foreach (var item in SurveyRanks)
                    if (Level(item)==rank && Price(item)<=budget && CanBuy(item)) return item;
            return null;
        }

        internal void Begin(Planet planet)
        {
            startIce=planet.Ice.Volume.Removed;
            startBiomass=planet.BiomassKg;
            planet.Currency.SetAmount(Science);
        }

        // Each field of research has its own diminishing returns per shift.
        // Pool work before rounding: splitting the same work between players
        // cannot increase the reward, and a late guest cannot reduce it.
        private static int Samples(float amount,int scale) =>
            amount>0 ? Mathf.Max(1,Mathf.RoundToInt(scale*Mathf.Sqrt(amount))) : 0;
        internal static int IceScience(float cubicMetres) => Samples(cubicMetres,16);
        internal static int GrowthScience(float kg) => Samples(kg,14);
        internal int Bonus(int science) => Mathf.RoundToInt(science*(BonusPercent/100f));
        internal static int ResearchYield(float ice,float kg) => IceScience(ice)+GrowthScience(kg);

        internal void Settle(Planet planet)
        {
            var total=planet.Ice.Volume.Removed;
            Settle((float)Math.Max(0,total-startIce),Mathf.Max(0,planet.BiomassKg-startBiomass),(float)total);
            planet.Currency.SetAmount(Science);
        }

        internal void Settle(float ice,float growth,float totalIce)
        {
            Melted=ice;
            Grown=growth;
            TotalMelted=totalIce;
            BaseReward=ResearchYield(Melted,Grown);
            BonusReward=Bonus(BaseReward);
            Science+=BaseReward+BonusReward;
            Revision++;
        }

        internal void Write(BinaryWriter writer,bool end)
        {
            writer.Write(Science);
            writer.Write(levels);
            writer.Write(TotalMelted);
            if (!end) return;
            writer.Write(Melted);
            writer.Write(Grown);
            writer.Write(BaseReward);
            writer.Write(BonusReward);
        }

        internal static int Bytes(bool end) => sizeof(int)+Prices.Length+sizeof(float)+(end ? 16 : 0);

        internal bool Read(BinaryReader reader,bool end,bool legacy=false)
        {
            int balance=reader.ReadInt32();
            int count=legacy ? (int)Research.Water : levels.Length;
            byte[] incoming=reader.ReadBytes(count);
            if (balance<0 || incoming.Length!=count) return false;
            if (legacy) Array.Resize(ref incoming,levels.Length);
            float total=legacy ? 0 : reader.ReadSingle();
            if (!(total>=0 && total<float.MaxValue)) return false;
            for (int i=0;i<levels.Length;i++)
                if (incoming[i]!=0 && (incoming[i]>Limit((Research)i) ||
                    !ValidInventory((Research)i,incoming,total))) return false;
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
            if (Science!=balance || TotalMelted!=total || !levels.AsSpan().SequenceEqual(incoming)) Revision++;
            Science=balance;
            TotalMelted=total;
            incoming.CopyTo(levels,0);
            return true;
        }

        // Legacy worlds already stored the exact cumulative volume in the
        // block snapshot. Do not count it again as a new shift's reward.
        internal void RestoreVolume(float volume) => TotalMelted=volume;
    }
}
