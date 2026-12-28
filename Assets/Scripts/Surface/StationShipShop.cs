using TMPro;
using UnityEngine;
using Shape=LittlePlanet.UI.EclipseGlyph.Shape;

namespace LittlePlanet.PlanetSystem
{
    internal sealed partial class StationScene
    {
        private void ShipOffers()
        {
            const float routes=-356,rewards=356;
            var sites=link.Sites;
            int open=link.OpenSites;
            ShipSection(routes,Shape.Rise,Lagoon,"Маршруты челнока",
                "Хост выбирает площадку в челноке перед вылетом.");
            ShipSection(rewards,Shape.Science,Gold,"Наука за смену",
                "Бонус экипажа действует только на лёд и озеленение.");

            LandingStrip(sites,open,routes);
            ShipOffer(Research.Navigation,routes,-72,"Навигация",
                open<sites.BaseCount ? $"Следующая площадка — «{sites.Name(open)}»." :
                open<sites.Count ? "Для высадки на полюсах откройте полярные маршруты." :
                "Открыты все площадки этой планеты.");
            ShipOffer(Research.Transfer,routes,-224,"Перелёт между зонами",
                $"Вместе у челнока   ·   F  выбрать зону   ·   E  перелёт за {Number(ExpeditionLink.TransferSeconds)} с");

            ShipOffer(Research.ShipIncome,rewards,80,"Доход корабля",
                "Раз за смену, если растопили лёд или вырастили траву.");
            ShipOffer(Research.IceRate,rewards,-72,"Таяние льда",
                "Больше науки за тот же объём растопленного льда.");
            ShipOffer(Research.GreenRate,rewards,-224,"Озеленение",
                "Больше науки за каждый килограмм новой биомассы.");
        }

        private void ShipSection(float x,Shape icon,Color tint,string title,string hint)
        {
            PanelFill(Box(offers,title,x,-12,688,596),Tray);
            Symbol(offers,icon,x-280,236,64,64,tint);
            LabelOffer(title,x+34,236,548,30,Color.white).fontStyle=FontStyles.Bold;
            LabelOffer(hint,x,190,620,18,Ice);
        }

        private void LandingStrip(LandingSites sites,int open,float x)
        {
            Paint(Box(offers,"Route divider",x,156,620,1),Line);
            int count=open<sites.BaseCount ? sites.BaseCount : sites.Count;
            float step=620f/count;
            for (int i=0;i<count;i++)
            {
                float cx=x-310+(i+.5f)*step;
                bool ready=i<open;
                var tint=ready ? Lagoon : i==open || i>=sites.BaseCount ? Gold : Dim;
                if (i>0)
                    Paint(Box(offers,"Route",cx-step*.5f,99,step-60,2),ready ? Lagoon : Line);
                PanelFill(Box(offers,"Landing",cx,99,50,46),ready ? Picked : Card);
                if (ready) LabelOffer((i+1).ToString("00"),cx,99,48,20,tint,TextAlignmentOptions.Center);
                else Padlock(cx,95,.81f,tint);
                var name=LabelOffer(count>sites.BaseCount ? sites.ShortName(i) : sites.Name(i),
                    cx,49,step-6,18,tint,TextAlignmentOptions.Center);
                name.fontSizeMax=18;
                name.fontSizeMin=15;
                name.enableAutoSizing=true;
            }
        }

        private void ShipOffer(Research item,float x,float y,string title,string hint)
        {
            var lab=link.Lab;
            int n=lab.Level(item),max=CrewResearch.Limit(item);
            Paint(Box(offers,"Rule",x,y+76,620,1),Line);
            LabelOffer(title,x-105,y+41,410,23,Color.white);

            // Custom planets may have too few safe landing sites for a route.
            if (item==Research.Navigation) max=Mathf.Min(max,link.Sites.BaseCount-1);
            if (max==0 || (item==Research.Transfer && link.Sites.BaseCount<=CrewResearch.TransferNavigation))
            {
                LabelOffer(item==Research.Navigation ? "На этой планете одна площадка."
                    : $"Для перелёта нужны хотя бы {CrewResearch.TransferNavigation+1} площадки на карте.",
                    x,y+7,620,18,Ice);
                LabelOffer("Недоступно на этой карте",x,y-37,620,18,Dim);
                return;
            }
            bool full=n>=max;
            for (int i=0;i<max;i++)
                PanelFill(Box(offers,"Level",x+219-26*(max-1-i),y+41,20,10),
                    i<n ? Lagoon : new Color(.17f,.30f,.37f));
            LabelOffer($"{n} / {max}",x+276,y+41,68,18,Ice,TextAlignmentOptions.Right);
            LabelOffer(hint,x,y+7,620,18,Ice);

            string StatValue(int offset)
            {
                float v=lab.Value(item,offset);
                if (item is Research.Navigation or Research.Transfer) return Number(v);
                string amount=(v>0 ? "+" : "")+Number(v);
                return item==Research.ShipIncome ? amount : amount+" %";
            }
            string stat=StatValue(0);
            if (!full) stat+="  ›  "+StatValue(1);
            if (item==Research.Navigation) stat="Площадок  "+(full ? link.OpenSites.ToString() : stat);
            if (item==Research.Transfer) stat="За смену  "+stat;
            if (item==Research.ShipIncome) stat+=" науки";
            LabelOffer(stat,x-210,y-37,200,20,Lagoon);
            if (full)
            {
                if (item==Research.Navigation && link.OpenSites<link.Sites.Count)
                {
                    ShopButton("Климат   ›",x+210,y-37,200,50,()=>SelectTab(3),size:18);
                    return;
                }
                LabelOffer(max==1 ? "Открыто" : "Максимум",x+210,y-37,200,18,Lagoon,TextAlignmentOptions.Center);
                return;
            }

            int price=lab.Price(item);
            string need=null;
            if (!lab.RequirementsMet(item,link.Progress.BiomassKg))
                need=item==Research.Transfer ? $"Навигация ур. {CrewResearch.TransferNavigation}" : "Нужен водоплюй";
            else if (lab.Science<price) need=$"Не хватает {price-lab.Science}";
            if (need!=null) LabelOffer(need,x,y-37,200,17,Gold,TextAlignmentOptions.Center);
            string action=item is Research.Transfer or Research.Navigation ? "Открыть" : "Улучшить";
            ResearchButton(item,action+"    "+price,x+210,y-37,200,50,18);
        }
    }
}
