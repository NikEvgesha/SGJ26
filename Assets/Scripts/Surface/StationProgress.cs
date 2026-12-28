using System.Globalization;
using TMPro;
using UnityEngine;
using Shape=LittlePlanet.UI.EclipseGlyph.Shape;

namespace LittlePlanet.PlanetSystem
{
    internal sealed partial class StationScene
    {
        private static string Number(float value,string format="0.##") =>
            value.ToString(format,CultureInfo.InvariantCulture).Replace('.',',');

        private readonly TMP_Text[] readings=new TMP_Text[4];
        private TMP_Text deckHint, nextShift, science, objective, instructions, museumNote, gardenNote;
        private TMP_Text meltTitle,greenValue;
        private RectTransform meltTrack,meltBar,greenGauge,greenBar;
        private TMP_Text waterHint, gardenSignal;
        private byte[] boardMap;
        private bool treeOnMap;
        private (Research item,string name)? suggestion;

        private FieldTool NextTool => FieldGuide.NextTool(link.Lab);
        private static readonly (Research item,string name)[] Suggestions={
            (Research.Navigation,"Навигация"), (Research.Transfer,"Перелёт"),
            (Research.ShipIncome,"Доход корабля"), (Research.IceRate,"Цена льда"), (Research.GreenRate,"Цена озеленения"),
            (Research.Duo,"Дуэт"), (Research.Water,"Водоплюй"),
            (Research.Lance,"Термолуч"), (Research.Scanner,"Сканер воды"),
            (Research.BurnerRadius,"Радиус горелки"), (Research.Duration,"Длительность смены"),
            (Research.Bonus,"Бонус к награде"), (Research.Sprint,"Скорость бега"),
            (Research.LanceRadius,"Радиус термолуча"), (Research.LanceReach,"Дальность термолуча"),
            (Research.LancePower,"Мощность термолуча"), (Research.ScanRadius,"Радиус сканера"),
            (Research.WaterRadius,"Радиус полива"), (Research.WaterReach,"Дальность полива"),
            (Research.WaterPower,"Мощность полива"), (Research.DuoPower,"Мощность Дуэта"),
            (Research.DuoReach,"Дальность Дуэта"), (Research.DuoRadius,"Радиус Дуэта")
        };

        private void BuildBoard()
        {
            var screen=view.ProgressScreen();
            var cyan=new Color(.43f,.93f,1);
            Paint(screen,new Color(.017f,.055f,.093f));
            Paint(Box(screen,"Flight plan",0,127,840,250),new Color(.037f,.129f,.163f));
            Paint(Box(screen,"Signal",-385,97,7,109),Gold);
            nextShift=Caption(screen,"",-177,199,420,32,Ice,TextAlignmentOptions.Left);
            science=Caption(screen,"",194,199,384,34,Gold,TextAlignmentOptions.Right);
            Symbol(screen,Shape.Horizon,0,162,783,9,cyan);
            objective=Caption(screen,"",12,128,740,50,Color.white,TextAlignmentOptions.Left);
            instructions=Caption(screen,"",12,67,740,31,Gold,TextAlignmentOptions.Left);
            gardenSignal=Caption(screen,"",12,24,740,23,new Color(.64f,1,.75f),TextAlignmentOptions.Left);
            Symbol(screen,Shape.Snowflake,-353,-49,68,68,cyan);
            meltTitle=Caption(screen,"Растоплено льда",-103,-49,400,31,Color.white,TextAlignmentOptions.Left);
            readings[0]=Caption(screen,"",233,-49,302,42,cyan,TextAlignmentOptions.Right);
            meltTrack=Box(screen,"Melt progress",0,-94,764,12);
            Paint(meltTrack,new Color(.12f,.28f,.34f));
            meltBar=Box(meltTrack,"Melted",0,0,0,12,new Vector2(0,.5f));
            meltBar.pivot=new Vector2(0,.5f);
            Paint(meltBar,cyan);
            greenGauge=Box(screen,"Dry land",202,-49,360,70);
            Symbol(greenGauge,Shape.Seedling,-152,0,64,64,Leaf);
            Caption(greenGauge,"Озеленено",-48,0,151,23,Color.white,TextAlignmentOptions.Left);
            greenValue=Caption(greenGauge,"",104,0,152,31,Leaf,TextAlignmentOptions.Right);
            var soil=Box(greenGauge,"Land progress",0,-45,360,12);
            Paint(soil,new Color(.12f,.28f,.34f));
            greenBar=Box(soil,"Green",0,0,0,12,new Vector2(0,.5f));
            greenBar.pivot=new Vector2(0,.5f);
            Paint(greenBar,Leaf);
            museumNote=Caption(screen,"",-201,-129,366,23,Ice,TextAlignmentOptions.Left);
            gardenNote=Caption(screen,"",198,-129,370,23,Ice,TextAlignmentOptions.Right);
            Paint(Box(screen,"Separator",0,-158,764,2),Line);

            Metric(1,Shape.Thermometer,-254,"Температура",Gold);
            Metric(2,Shape.Wind,9,"Атмосфера",new Color(.69f,.79f,1));
            Metric(3,Shape.Sprout,263,"Биомасса",new Color(.55f,.94f,.7f));

            foreach (var label in new[] {deckHint,stationCount,nextShift,science,objective,instructions,museumNote,gardenNote,gardenSignal,
                         readings[0],readings[1],readings[2],readings[3]})
            {
                label.fontSizeMax=label.fontSize;
                label.fontSizeMin=label.fontSize*.72f;
                label.enableAutoSizing=true;
            }

            void Metric(int i,Shape glyph,int x,string title,Color tint)
            {
                Symbol(screen,glyph,x-96,-204,64,64,tint);
                Caption(screen,title,x+34,-185,182,21,Ice,TextAlignmentOptions.Left);
                readings[i]=Caption(screen,"",x+34,-220,182,33,tint,TextAlignmentOptions.Left);
            }
        }

        private void ShowProgress(PlanetProgress progress)
        {
            if (nextShift==null) BuildBoard();
            // Only choose a starting tab on arrival. Never interrupt a browsing player.
            suggestion=link.Purchases==HubPurchase.None ? SuggestedUpgrade(link) : null;
            if (progress.Complete) shopTab=3;
            else if (suggestion is { } tip)
                shopTab=tip.item>=Research.ThermalFleet ? 3 : tip.item>=Research.Navigation ? 1 : tip.item is Research.Duration or Research.Sprint or Research.Bonus
                    or Research.Scanner or Research.ScanRadius ? 2 : 0;
            else shopTab=0;
            showing=shopTab==0 && suggestion.HasValue ? FieldGuide.ForResearch(suggestion.Value.item)
                : link.Shift>0 && !link.Lab.HasDuo && link.Purchases==HubPurchase.None ? NextTool : run.Equipped;
            showWater=showing==FieldTool.Water || showing==FieldTool.Duo && run.WaterMode;
            toolAngle=22;
            toolPitch=12;
            UpdateFlightPlan();

            float percent=progress.Melted*100;
            string melt=percent>0 && percent<.0001f ? "<0,0001" : Number(percent,"0.####");
            string threshold=IceOcean.UnlockPercent;
            if (progress.Melted<IceOcean.UnlockFraction && melt==threshold) melt="<"+melt;
            readings[0].text=melt+" %";
            readings[1].text=Number(progress.TemperatureC,"0.0")+" °C";
            readings[2].text=Number(progress.Atmosphere)+" %";
            readings[3].text=Number(progress.BiomassKg)+" кг";

            museumNote.text=link.Shift==0 ? "Музей после первой смены" : "Музей у спирали   ·   E у двери";
            // The greenhouse unlocks on dry maps too. Scanner and water still use HasWater.
            bool garden=progress.Melted>=IceOcean.UnlockFraction;
            gardenNote.text=garden ? "Оранжерея наверху   ·   E у двери" : $"Оранжерея при {threshold} %";
            // Before the first sea show progress to its threshold. Afterwards
            // both meters describe the planet, including the locked poles.
            greenGauge.gameObject.SetActive(garden);
            greenBar.sizeDelta=new Vector2(360*Mathf.Clamp01(progress.Green),12);
            greenValue.text=ClimatePercent(progress.Green);
            meltTitle.text=garden ? "Растоплено" : "Растоплено льда";
            meltTitle.rectTransform.anchoredPosition=new Vector2(garden ? -222 : -103,-49);
            meltTitle.fontSize=garden ? 23 : 31;
            meltTitle.rectTransform.sizeDelta=new Vector2(garden ? 162 : 400,54);
            readings[0].fontSizeMax=garden ? 31 : 42;
            readings[0].fontSizeMin=garden ? 21 : 30;
            readings[0].rectTransform.anchoredPosition=new Vector2(garden ? -96 : 233,-49);
            readings[0].rectTransform.sizeDelta=new Vector2(garden ? 148 : 302,70);
            if (garden) readings[0].text=ClimatePercent(progress.Melted);
            meltTrack.anchoredPosition=new Vector2(garden ? -202 : 0,-94);
            meltTrack.sizeDelta=new Vector2(garden ? 360 : 764,12);
            float fraction=garden ? progress.Melted : progress.Melted/IceOcean.UnlockFraction;
            meltBar.sizeDelta=new Vector2(meltTrack.sizeDelta.x*Mathf.Clamp01(fraction),12);
        }

        internal static (Research item,string name)? SuggestedUpgrade(ExpeditionLink link,bool includeClimate=true)
        {
            if (link.Progress.Complete) return null;
            var lab=link.Lab;
            bool survey=lab.HasDuo && !lab.HasScanner && PlanetLayout.Active.HasWater;
            // Offer one shortcut before irrigation. Keep enough science for the water tool
            // before offering further routes. No research is purchased automatically.
            if (link.CanPurchase(Research.Navigation) && (WorldSave.FlightPreview ||
                lab.HasLance && lab.Level(Research.Bonus)>0 && !lab.HasWater && !lab.CanBuy(Research.Water) &&
                lab.Level(Research.Navigation)==0)) return (Research.Navigation,"Навигация");
            // Even a crew that combined its tools early still needs routes. Keep
            // the scanner budget intact once water is available for surveying.
            if (lab.HasLance && lab.HasWater && !link.CanPurchase(Research.Duo) &&
                !(survey && link.Progress.HasWater))
            {
                if (link.CanPurchase(Research.Transfer)) return (Research.Transfer,"Перелёт");
                if (lab.Level(Research.Navigation)<CrewResearch.TransferNavigation && link.CanPurchase(Research.Navigation))
                    return (Research.Navigation,"Навигация");
                if (lab.Level(Research.Transfer)>0)
                {
                    if (lab.Level(Research.Duration)==0 && link.CanPurchase(Research.Duration))
                        return (Research.Duration,"Длительность смены");
                    if (lab.Level(Research.Sprint)==0 && link.CanPurchase(Research.Sprint))
                        return (Research.Sprint,"Скорость бега");
                }
            }
            if (link.OpenSites>1 && !lab.HasWater && lab.HasLance && !lab.CanBuy(Research.Water)) return null;
            if (!lab.HasDuo || survey)
            {
                var next=survey ? lab.SurveyUpgrade(link.Progress.HasWater) : lab.Recommended(link.Progress.BiomassKg);
                foreach (var entry in Suggestions)
                    if (entry.item==next && link.CanPurchase(entry.item)) return entry;
                return null;
            }
            if (includeClimate && ClimatePlan.Suggest(link) is Research climate)
                return (climate,climate==Research.Navigation ? "Навигация" : ClimatePlan.Name(climate));
            if (includeClimate && ClimatePlan.SavingFor(link)!=null) return null;
            int cost=int.MaxValue;
            (Research item,string name)? best=null;
            foreach (var entry in Suggestions)
            {
                if (entry.item==Research.BurnerRadius || !link.CanPurchase(entry.item)) continue;
                int price=link.Lab.Price(entry.item);
                if (price>=cost) continue;
                cost=price;
                best=entry;
            }
            return best;
        }

        // A guest can receive the orbital snapshot after the station opens.
        // Update this line without resetting a selected tool or a shop tab.
        private void UpdateGardenSignal()
        {
            if (boardMap!=link.GlobeMap)
            {
                boardMap=link.GlobeMap;
                treeOnMap=OrbitalMelt.HasTree(boardMap);
            }
            if (gardenSignal==null) return;
            var p=link.Progress;
            gardenSignal.text=p.Complete ? "Вся суша озеленена   ·   Полярные районы восстановлены" :
                p.AutoIce>0 || p.AutoGrowth>0
                    ? $"Дроны за смену   ·   {Number(p.AutoIce,"0")} м³ льда   ·   {Number(p.AutoGrowth,"0")} кг растений" :
                link.Lab.Level(Research.ThermalFleet)>0 ? "Дроны работают автоматически в конце каждой смены" :
                treeOnMap ? "Первое дерево расцвело   ·   Найдите золотое кольцо в окне" :
                link.Lab.HasWater ? "Поливайте землю под открытым небом до цветения" : "";
        }

        private void UpdateFlightPlan()
        {
            if (nextShift==null) return;
            UpdateGardenSignal();
            var lab=link.Lab;
            nextShift.text=$"СМЕНА {link.Shift+1:00}    ·    {link.Duration} с";
            science.text=$"Наука    {lab.Science}";
            if (waterHint!=null && lab.HasScanner) waterHint.text="На поверхности нажмите T для поиска воды";

            // After the scanner, allow a full round of fleet purchases in one
            // visit. Refresh the board without changing the open terminal tab.
            bool climatePhase=lab.HasDuo && lab.HasScanner && link.Progress.HasWater;
            var offer=climatePhase ? SuggestedUpgrade(link) : suggestion;
            string hint="К челноку   ·   E у люка";
            objective.text="Вылет на планету";
            instructions.text="Нажмите E у люка. На льду зажмите ЛКМ.";
            if (link.Progress.Complete)
            {
                hint="Планета восстановлена";
                objective.text="Планета ожила!";
                instructions.text="Подойдите к окну и нажмите E для обзора";
            }
            else if (WorldSave.FlightPreview && lab.Level(Research.Navigation)==0)
            {
                hint="Терминал   ·   Корабль";
                objective.text="Откройте новые маршруты";
                instructions.text="Купите навигацию во вкладке «Корабль»";
            }
            else if (WorldSave.TreePreview && !treeOnMap)
            {
                objective.text="Вырастите первое дерево";
                instructions.text="Удерживайте ЛКМ у корней после высадки";
            }
            else if (link.Purchases!=HubPurchase.None && !climatePhase)
            {
                objective.text="Испытайте улучшения";
                if (lab.Level(Research.Poles)>0)
                    instructions.text="Выберите полюс в челноке перед вылетом";
                else if (lab.Level(Research.ThermalFleet)>0)
                    instructions.text="Работайте у экватора вместе с дронами";
                else if ((link.Purchases&HubPurchase.Duo)!=0) instructions.text="4   Дуэт    ·    ПКМ меняет нагрев и полив";
                else if ((link.Purchases&HubPurchase.Water)!=0) instructions.text="3   Водоплюй   ·   Полейте открытую почву";
                else if ((link.Purchases&HubPurchase.Scanner)!=0) instructions.text="На планете нажмите T для поиска воды.";
                else if (link.OpenSites>1)
                    instructions.text="E у люка   ·   Выберите площадку в челноке";
                else if (lab.HasDuo && !lab.HasScanner && PlanetLayout.Active.HasWater)
                    instructions.text="Shift   ·   Бегите к свежему льду у экватора";
                else if ((link.Purchases&HubPurchase.Lance)!=0) instructions.text="На планете выберите термолуч клавишей 2.";
                else instructions.text="Подойдите к люку челнока и нажмите E.";
            }
            else if (offer is { } tip)
            {
                hint=$"Терминал   ·   {tip.name}";
                objective.text=tip.item switch
                {
                    Research.Duration => $"Продлите смену до {link.Duration+CrewResearch.ExtraSeconds} с",
                    Research.Sprint => $"Спринт   +{Number(lab.Value(Research.Sprint,1))} %",
                    _ => "Откройте улучшения"
                };
                if (tip.item>=Research.ThermalFleet)
                {
                    objective.text=tip.item==Research.Poles ? "Откройте оба полюса" : tip.name;
                    instructions.text=tip.item==Research.Poles ? "E у терминала   ·   Климат   ·   Бесплатно" :
                        $"E у терминала   ·   Климат   ·   {lab.Price(tip.item)} науки";
                }
                else instructions.text=$"{tip.name} за {lab.Price(tip.item)} ед. науки   ·   E у терминала";
            }
            else if (lab.HasDuo && !lab.HasScanner && PlanetLayout.Active.HasWater)
            {
                objective.text="Цель   ·   Сканер воды";
                instructions.text=link.Progress.HasWater ? FieldGuide.ScanGoal(lab,link.Progress.Melted)
                    : "Shift   ·   Бегите к свежему льду у экватора";
            }
            else if (ClimatePlan.SavingFor(link) is Research tech)
            {
                objective.text=ClimatePlan.Name(tech);
                instructions.text=$"Накопите ещё {lab.Price(tech)-lab.Science} науки   ·   Климат";
            }
            else if (lab.Level(Research.ThermalFleet)>0)
            {
                bool polar=lab.Level(Research.Poles)>0;
                objective.text=polar ? "Восстановите планету" : "Подготовьте полярный вылет";
                instructions.text=polar ? "Растопите лёд и озелените сушу" :
                    "Климат   ·   "+ClimatePlan.Lock(link,Research.Poles);
            }
            else if (lab.HasDuo) instructions.text="4   Дуэт    ·    ПКМ меняет нагрев и полив";
            else if (link.Shift>0)
            {
                objective.text="Цель   ·   "+FieldGuide.Name(NextTool);
                instructions.text=FieldGuide.Need(lab,NextTool,link.Progress.BiomassKg);
            }
            deckHint.text=link.Aboard ? "На борту челнока" : hint;
        }
    }
}
