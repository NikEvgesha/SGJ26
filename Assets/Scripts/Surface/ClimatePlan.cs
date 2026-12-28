using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    // Per crew and per shift. A warm, established ecosystem slowly takes
    // over from manual work. The lab and the actual settlement share this curve.
    internal static class ClimatePlan
    {
        internal const int BoostPerRank=20;
        internal const int ManualIce=40,ManualGrowth=80,ManualBoost=20;
        internal static bool Active(ExpeditionLink link) => link.Lab.Level(Research.ThermalFleet)>0 &&
            (link.Lab.Melted>=ManualIce || link.Lab.Grown>=ManualGrowth);
        private static readonly float[] Thresholds={IceOcean.UnlockFraction,.006f,.025f,.08f,.22f};
        internal static string Name(Research item) => item switch
        {
            Research.ThermalFleet=>"Тепловые дроны",
            Research.SeederFleet=>"Посевные дроны",
            Research.Climate=>"Климат",
            Research.Poles=>"Полярные маршруты",
            _=>""
        };

        internal static string Lock(ExpeditionLink link,Research item)
        {
            var lab=link.Lab;
            int rank=lab.Level(item);
            if (rank>=CrewResearch.Limit(item)) return "";
            if (link.Progress.Melted<IceOcean.UnlockFraction) return "Таяние "+IceOcean.UnlockPercent+" %";
            if (!lab.HasDuo) return "Нужен «Дуэт»";
            if (PlanetLayout.Active.HasWater && !lab.HasScanner) return "Нужен сканер воды";
            int heat=lab.Level(Research.ThermalFleet);
            int seeds=lab.Level(Research.SeederFleet);
            switch(item)
            {
                case Research.ThermalFleet:
                    if (link.Progress.Melted<Thresholds[rank])
                        return "Таяние "+(Thresholds[rank]*100).ToString("0.##").Replace('.',',')+" %";
                    break;
                case Research.SeederFleet:
                    if (heat<=rank) return "Тепловые дроны ур. "+(rank+1);
                    break;
                case Research.Climate:
                    if (seeds<=rank) return "Посевные дроны ур. "+(rank+1);
                    break;
                case Research.Poles:
                    if (lab.Level(Research.Navigation)<link.Sites.BaseCount-1) return "Откройте обычные площадки";
                    if (lab.Level(Research.Climate)==0) return "Нужен климат I";
                    if (link.Progress.Melted<.10f || link.Progress.Green<.05f) return "10 % льда и 5 % зелени";
                    break;
            }
            return "";
        }

        internal static Research? Suggest(ExpeditionLink link)
        {
            if (link.CanPurchase(Research.Poles)) return Research.Poles;
            if (link.Lab.Level(Research.ThermalFleet)>0 && link.CanPurchase(Research.Navigation))
                return Research.Navigation;
            if (link.CanPurchase(Research.SeederFleet)) return Research.SeederFleet;
            if (link.CanPurchase(Research.ThermalFleet)) return Research.ThermalFleet;
            if (link.CanPurchase(Research.Climate)) return Research.Climate;
            return null;
        }

        // When an unlocked fleet rank is still too expensive, reserve
        // science for it instead of recommending unrelated cheap purchases.
        internal static Research? SavingFor(ExpeditionLink link)
        {
            if (link.Progress.Complete) return null;
            for (var item=Research.ThermalFleet;item<=Research.Climate;item++)
                if (link.Lab.Level(item)<CrewResearch.Limit(item) && Lock(link,item).Length==0 &&
                    link.Lab.Science<link.Lab.Price(item)) return item;
            return null;
        }

        internal static float Team(int players) => 1+.48f*Mathf.Log(Mathf.Clamp(players,1,4),2);
        internal static float Output(ExpeditionLink link,Research item,int offset=0)
        {
            int n=Mathf.Clamp(link.Lab.Level(item)+offset,0,CrewResearch.Limit(item));
            if (n==0) return 0;
            float baseRate=item switch
            {
                Research.ThermalFleet=>160+290*n,
                Research.SeederFleet=>310+540*n,
                _=>0
            };
            return baseRate*(1+.01f*BoostPerRank*link.Lab.Level(Research.Climate))*
                (1+.50f*Mathf.Sqrt(link.Progress.Green));
        }
    }
}
