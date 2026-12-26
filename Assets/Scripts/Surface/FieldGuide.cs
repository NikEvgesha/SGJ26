using System.Globalization;
using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    internal static class FieldGuide
    {
        internal const int Count=4;
        private static readonly string[] Names={"Горелка","Термолуч","Водоплюй","Дуэт"};
        private static readonly Research[] Licences={Research.BurnerRadius,Research.Lance,Research.Water,Research.Duo};
        private static readonly Research[] Radii={Research.BurnerRadius,Research.LanceRadius,Research.WaterRadius,Research.DuoRadius};
        internal static string Name(FieldTool tool) => Names[(int)tool];
        internal static Research Licence(FieldTool tool) => Licences[(int)tool];
        internal static Research Part(FieldTool tool,int index) => (Research)((int)Radii[(int)tool]+index);

        internal static FieldTool ForResearch(Research item) => item switch
        {
            Research.Lance or Research.LancePower or Research.LanceRadius or Research.LanceReach => FieldTool.Lance,
            Research.Water or Research.WaterPower or Research.WaterRadius or Research.WaterReach => FieldTool.Water,
            Research.Duo or Research.DuoPower or Research.DuoRadius or Research.DuoReach => FieldTool.Duo,
            _=>FieldTool.Burner
        };

        internal static FieldTool Cycle(CrewResearch lab,FieldTool from,int delta)
        {
            for (int i=0;i<Count;i++)
            {
                from=(FieldTool)(((int)from+delta+Count)%Count);
                if (lab.HasTool(from)) return from;
            }
            return FieldTool.Burner;
        }

        internal static FieldTool NextTool(CrewResearch lab) =>
            !lab.HasLance ? FieldTool.Lance : !lab.HasWater ? FieldTool.Water : FieldTool.Duo;

        internal static string ScanGoal(CrewResearch lab,float melt)
        {
            int price=lab.Price(Research.Scanner);
            if (melt>=IceOcean.UnlockFraction)
                return lab.Science>=price ? "Откройте в ангаре за "+price+" ед. науки"
                    : "Не хватает "+(price-lab.Science)+" ед. науки";
            string percent=(Mathf.Floor(melt*1000000)/10000).ToString("0.####",CultureInfo.InvariantCulture).Replace('.',',');
            return "Растоплено "+percent+" из "+Volume(IceOcean.UnlockFraction*100)+" % льда   ·   "+price+" ед. науки";
        }

        internal static float Threshold(FieldTool tool) => tool switch
        {
            FieldTool.Water=>CrewResearch.WaterThreshold,
            FieldTool.Duo=>CrewResearch.DuoThreshold,
            _=>0
        };

        internal static string Volume(float amount)
        {
            if (amount>0 && amount<.01f) return "<0,01";
            return (Mathf.Floor(amount*100)/100).ToString("0.##",CultureInfo.InvariantCulture).Replace('.',',');
        }

        internal static string Need(CrewResearch lab,FieldTool tool,float biomass=0,float? liveIce=null,int forecast=0)
        {
            if (lab.HasTool(tool)) return "В арсенале";
            if (tool==FieldTool.Duo && !lab.HasLance) return "Откройте термолуч";
            if (tool==FieldTool.Duo && !lab.HasWater) return "Откройте водоплюй";
            float threshold=Threshold(tool);
            bool plants=tool==FieldTool.Duo;
            float amount=plants ? biomass : liveIce ?? lab.TotalMelted;
            if (amount<threshold)
            {
                // Show the complement of the displayed progress, down to the last hundredth.
                int cents=Mathf.RoundToInt(threshold*100)-Mathf.FloorToInt(amount*100);
                string left=(cents/100m).ToString("0.##",CultureInfo.InvariantCulture).Replace('.',',');
                return plants ? "Вырастите ещё "+left+" кг травы" : "Растопите ещё "+left+" м³ льда";
            }
            int price=lab.Price(Licence(tool));
            int needed=price-lab.Science-forecast;
            return needed>0 ? "Не хватает "+needed+" ед. науки" :
                "Откройте в ангаре за "+price+" ед. науки";
        }
    }
}
