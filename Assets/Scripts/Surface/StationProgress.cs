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
        private RectTransform meltBar;
        private TMP_Text waterHint;
        private (Research item,string name)? suggestion;

        private FieldTool NextTool => FieldGuide.NextTool(link.Lab);
        private static readonly (Research item,string name)[] Suggestions={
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
            Symbol(screen,Shape.Snowflake,-353,-49,68,68,cyan);
            Caption(screen,"Растоплено льда",-103,-49,400,31,Color.white,TextAlignmentOptions.Left);
            readings[0]=Caption(screen,"",233,-49,302,42,cyan,TextAlignmentOptions.Right);
            var track=Box(screen,"Melt progress",0,-94,764,12);
            Paint(track,new Color(.12f,.28f,.34f));
            meltBar=Box(track,"Melted",0,0,0,12,new Vector2(0,.5f));
            meltBar.pivot=new Vector2(0,.5f);
            Paint(meltBar,cyan);
            museumNote=Caption(screen,"",-201,-129,366,23,Ice,TextAlignmentOptions.Left);
            gardenNote=Caption(screen,"",198,-129,370,23,Ice,TextAlignmentOptions.Right);
            Paint(Box(screen,"Separator",0,-158,764,2),Line);

            Metric(1,Shape.Thermometer,-254,"Температура",Gold);
            Metric(2,Shape.Wind,9,"Атмосфера",new Color(.69f,.79f,1));
            Metric(3,Shape.Sprout,263,"Биомасса",new Color(.55f,.94f,.7f));

            foreach (var label in new[] {deckHint,stationCount,nextShift,science,objective,instructions,museumNote,gardenNote,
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
            suggestion=link.Purchases==HubPurchase.None ? SuggestedUpgrade() : null;
            if (suggestion is { } tip)
                shopTab=tip.item is Research.Duration or Research.Sprint or Research.Bonus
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
            string threshold=Number(IceOcean.UnlockFraction*100,"0.####");
            if (progress.Melted<IceOcean.UnlockFraction && melt==threshold) melt="<"+melt;
            readings[0].text=melt+" %";
            readings[1].text=Number(progress.TemperatureC,"0.0")+" °C";
            readings[2].text=Number(progress.Atmosphere)+" %";
            readings[3].text=Number(progress.BiomassKg)+" кг";

            museumNote.text=link.Shift==0 ? "Музей после первой смены" : "Музей слева   ·   E у двери";
            // The greenhouse unlocks on dry maps too. Scanner and water still use HasWater.
            bool garden=progress.Melted>=IceOcean.UnlockFraction;
            gardenNote.text=garden ? "Оранжерея наверху   ·   E у двери" : $"Оранжерея при {threshold} %";
            meltBar.sizeDelta=new Vector2(764*Mathf.Clamp01(progress.Melted/IceOcean.UnlockFraction),12);
        }

        private (Research item,string name)? SuggestedUpgrade()
        {
            var lab=link.Lab;
            bool survey=lab.HasDuo && !lab.HasScanner && PlanetLayout.Active.HasWater;
            if (!lab.HasDuo || survey)
            {
                var next=survey ? lab.SurveyUpgrade(link.Progress.HasWater) : lab.Recommended(link.Progress.BiomassKg);
                foreach (var entry in Suggestions)
                    if (entry.item==next && link.CanPurchase(entry.item)) return entry;
                return null;
            }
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

        private void UpdateFlightPlan()
        {
            if (nextShift==null) return;
            var lab=link.Lab;
            nextShift.text=$"СМЕНА {link.Shift+1:00}    ·    {link.Duration} с";
            science.text=$"Наука    {lab.Science}";
            if (waterHint!=null && lab.HasScanner) waterHint.text="На поверхности нажмите T для поиска воды";

            // Send the crew back to try a purchase before suggesting another.
            string hint="К челноку   ·   E у люка";
            objective.text="Вылет на планету";
            instructions.text="Нажмите E у люка. На льду зажмите ЛКМ.";
            if (link.Purchases!=HubPurchase.None)
            {
                objective.text="Испытайте улучшения";
                if ((link.Purchases&HubPurchase.Duo)!=0) instructions.text="4   Дуэт    ·    ПКМ меняет нагрев и полив";
                else if ((link.Purchases&HubPurchase.Water)!=0) instructions.text="3   Водоплюй   ·   Полейте открытую почву";
                else if (lab.HasDuo && !lab.HasScanner && PlanetLayout.Active.HasWater)
                    instructions.text="Shift   ·   Бегите к свежему льду у экватора";
                else if ((link.Purchases&HubPurchase.Scanner)!=0) instructions.text="На планете нажмите T для поиска воды.";
                else if ((link.Purchases&HubPurchase.Lance)!=0) instructions.text="На планете выберите термолуч клавишей 2.";
                else instructions.text="Подойдите к люку челнока и нажмите E.";
            }
            else if (suggestion is { } tip)
            {
                hint=$"Терминал   ·   {tip.name}";
                objective.text="Откройте улучшения";
                instructions.text=$"{tip.name} за {lab.Price(tip.item)} ед. науки   ·   E у экрана";
            }
            else if (lab.HasDuo && !lab.HasScanner && PlanetLayout.Active.HasWater)
            {
                objective.text="Цель   ·   Сканер воды";
                instructions.text=link.Progress.HasWater ? FieldGuide.ScanGoal(lab,link.Progress.Melted)
                    : "Shift   ·   Бегите к свежему льду у экватора";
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
