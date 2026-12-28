using LittlePlanet.UI;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Shape=LittlePlanet.UI.EclipseGlyph.Shape;

namespace LittlePlanet.PlanetSystem
{
    internal sealed partial class StationScene
    {
        private FieldStudio bench;
        private Texture2D blueprint;
        private RawImage modelPhoto;
        private FieldTool showing;
        private bool showWater,turning;
        private FieldTool? lastDisplay;
        private bool displayUnlocked;
        private float reveal;
        private float toolAngle=22,toolPitch=12;
        private static readonly Color Wet=new(.28f,.84f,1),Flare=new(1,.63f,.27f);
        private Color Accent => showWater ? Wet : Flare;
        private static readonly string[] ToolStats={"Радиус","Дальность","Мощность"};

        private void ReleaseBench()
        {
            bench?.Dispose();
            bench=null;
            if (blueprint!=null) Destroy(blueprint);
            blueprint=null;
            modelPhoto=null;
            lastDisplay=null;
            reveal=0;
            turning=false;
        }

        private TMP_Text LabelOffer(string text,float x,float y,float width,int size,Color color,
            TextAlignmentOptions align=TextAlignmentOptions.Left)
        {
            var l=Caption(offers,text,x,y,width,size,color,align);
            l.overflowMode=TextOverflowModes.Truncate;
            return l;
        }

        private RectTransform ShopButton(string text,float x,float y,float w,float h,UnityAction act,
            bool selected=false,bool buy=false,int size=20,Color? background=null)
        {
            var rect=Box(offers,text,x,y,w,h);
            if (selected) PanelFill(rect,Lagoon);
            var fill=selected ? Box(rect,"Face",0,0,w-4,h-4) : rect;
            var tint=background ?? (buy ? Gold : selected ? Picked : Card);
            var image=PanelFill(fill,tint,act!=null);
            if (act!=null)
            {
                var b=rect.gameObject.AddComponent<EclipseButton>();
                b.navigation=new Navigation{mode=Navigation.Mode.None};
                b.targetGraphic=image;
                b.transition=Selectable.Transition.None;
                b.Hover=over=>image.color=over ? Color.Lerp(tint,Color.white,.14f) : tint;
                b.onClick.AddListener(act);
            }
            if (size>0)
            {
                var label=LabelOffer(text,x,y,w-10,size,buy?Color.black:selected?Lagoon:act==null?Dim:Color.white,TextAlignmentOptions.Center);
                if (buy) label.fontStyle=FontStyles.Bold;
            }
            return rect;
        }

        private RawImage ShopImage(Texture texture,float x,float y,float w,float h,Color? tint=null)
        {
            var r=Box(offers,"Display",x,y,w,h).gameObject.AddComponent<RawImage>();
            r.texture=texture;
            r.raycastTarget=false;
            r.color=tint ?? Color.white;
            return r;
        }

        private void Padlock(float x,float y,float scale,Color colour,RectTransform parent=null)
        {
            var body=Box(parent ?? offers,"Lock",x,y,26,21);
            body.localScale=Vector3.one*scale;
            PanelFill(Box(body,"Loop",0,10,19,22),colour);
            PanelFill(Box(body,"Gap",0,10,11,14),Card);
            PanelFill(Box(body,"Latch",0,0,26,20),colour);
            PanelFill(Box(body,"Key",0,0,5,10),Card);
        }

        private Texture2D Blueprint()
        {
            if (blueprint!=null) return blueprint;
            const int w=740,h=418;
            blueprint=new Texture2D(w,h,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp};
            var pixels=new Color32[w*h];
            for (int y=0;y<h;y++) for (int x=0;x<w;x++)
            {
                float dx=x-w*.5f,dy=y-h*.5f;
                float r=Mathf.Sqrt(dx*dx+dy*dy);
                float rim=Mathf.Clamp01(1.25f-Mathf.Abs(r-175));
                float grid=x%37==0 || (y+13)%37==0 ? .036f : 0;
                float f=Mathf.Clamp01(1-r/391);
                pixels[y*w+x]=Color.Lerp(new Color(.045f,.122f,.18f),new Color(.17f,.37f,.44f),f*f)
                    +new Color(.56f,.86f,1,0)*(grid+.08f*rim);
            }
            blueprint.SetPixels32(pixels);
            blueprint.Apply(false,true);
            return blueprint;
        }

        private void BrowseTool(FieldTool next)
        {
            showing=next;
            showWater=next==FieldTool.Water || next==FieldTool.Duo && run.WaterMode;
            toolAngle=22;
            toolPitch=12;
            turning=false;
            ShowOffers();
        }

        private void ScrollTool(int step) => BrowseTool((FieldTool)(((int)showing+4+step)%4));

        private void RevealTool()
        {
            if (reveal<=0 || modelPhoto==null) return;
            reveal=turning ? 0 : Mathf.Max(0,reveal-Time.unscaledDeltaTime/.42f);
            float t=reveal*reveal;
            modelPhoto.rectTransform.localScale=Vector3.one*(1-.15f*t);
            modelPhoto.texture=bench.Inspect(showing,showWater,link.Lab.Rank(showing),toolAngle+39*t,toolPitch);
        }

        private void BenchInput(Keyboard keys)
        {
            var mouse=Mouse.current;
            float wheel=mouse==null ? 0 : mouse.scroll.ReadValue().y;
            if (keys.aKey.wasPressedThisFrame || keys.leftArrowKey.wasPressedThisFrame || wheel>0) ScrollTool(-1);
            else if (keys.dKey.wasPressedThisFrame || keys.rightArrowKey.wasPressedThisFrame || wheel<0) ScrollTool(1);
            else if (keys.digit1Key.wasPressedThisFrame) BrowseTool(FieldTool.Burner);
            else if (keys.digit2Key.wasPressedThisFrame) BrowseTool(FieldTool.Lance);
            else if (keys.digit3Key.wasPressedThisFrame) BrowseTool(FieldTool.Water);
            else if (keys.digit4Key.wasPressedThisFrame) BrowseTool(FieldTool.Duo);
            if (mouse==null || modelPhoto==null) return;
            if (mouse.leftButton.wasPressedThisFrame)
                turning=RectTransformUtility.RectangleContainsScreenPoint(modelPhoto.rectTransform,mouse.position.ReadValue());
            if (!mouse.leftButton.isPressed) turning=false;
            if (!turning || !link.Lab.HasTool(showing)) return;
            var delta=mouse.delta.ReadValue();
            toolAngle=(toolAngle-delta.x*.55f)%360;
            toolPitch=Mathf.Clamp(toolPitch+delta.y*.3f,-30,30);
            modelPhoto.texture=bench.Inspect(showing,showWater,link.Lab.Rank(showing),toolAngle,toolPitch);
        }

        private void ToolBench()
        {
            bench??=new FieldStudio(transform);
            var lab=link.Lab;
            bool owned=lab.HasTool(showing);
            // Only reveal a new purchase. Balance refreshes keep the inspection angle.
            reveal=owned && lastDisplay==showing && !displayUnlocked ? 1 : 0;
            lastDisplay=showing;
            displayUnlocked=owned;
            ShopImage(Blueprint(),-331,77,740,418);
            var image=bench.Inspect(showing,showWater,lab.Rank(showing),toolAngle,toolPitch);
            if (!owned) ShopImage(image,-331,86,577,361,new Color(.42f,.88f,1,.84f));
            modelPhoto=ShopImage(image,-331,85,566,354,owned ? Color.white : new Color(.025f,.048f,.077f));
            if (reveal>0) RevealTool();
            LabelOffer("0"+((int)showing+1)+"   /   04",-600,250,144,18,Ice);
            ShopButton("<",-659,78,54,68,()=>ScrollTool(-1),size:29);
            ShopButton(">",-3,78,54,68,()=>ScrollTool(1),size:29);
            if (owned)
            {
                LabelOffer("Вращайте мышью    ·    Листайте колёсиком",-331,-98,640,17,Ice,TextAlignmentOptions.Center);
                ShopButton("Сбросить вид",-55,249,150,40,()=>BrowseTool(showing),size:16);
            }
            else
            {
                Padlock(-331,77,1.68f,Gold);
                LabelOffer("Модель откроется после покупки",-331,-98,620,18,Gold,TextAlignmentOptions.Center);
            }

            for(int i=0;i<FieldGuide.Count;i++)
            {
                var tool=(FieldTool)i;
                bool have=lab.HasTool(tool),usingIt=run.Equipped==tool;
                float x=-613+188*i;
                ShopButton(FieldGuide.Name(tool),x,-233,176,156,()=>BrowseTool(tool),showing==tool,size:0);
                LabelOffer((i+1).ToString(),x-58,-182,24,17,Dim);
                var thumbnail=bench.Icon(tool,lab.Rank(tool));
                ShopImage(thumbnail,x,-202,128,80,have?Color.white:new Color(.055f,.12f,.17f));
                if (!have) Padlock(x+60,-182,.65f,Gold);
                LabelOffer(FieldGuide.Name(tool),x,-254,172,20,usingIt?Lagoon:Color.white,TextAlignmentOptions.Center);
                string status=usingIt?"Выбрано":have?"В арсенале":lab.Price(FieldGuide.Licence(tool))+" науки";
                LabelOffer(status,x,-283,164,16,usingIt?Lagoon:have?Ice:Gold,TextAlignmentOptions.Center);
            }

            PanelFill(Box(offers,"Specification",386,-12,628,597),Tray);
            string name=FieldGuide.Name(showing);
            Symbol(offers,showWater?Shape.Drop:Shape.Flame,126,232,48,48,Accent);
            LabelOffer(name,343,235,362,35,Color.white).fontStyle=FontStyles.Bold;
            LabelOffer("Клавиша   "+((int)showing+1),581,234,163,17,Ice,TextAlignmentOptions.Right);
            string description=showing switch
            {
                FieldTool.Burner=>"Плавит лёд вблизи. Удобна для точных проходов.",
                FieldTool.Lance=>"Струя огня пробивает лёд до самой почвы.",
                FieldTool.Water=>"Полейте почву. Рост травы приносит науку.",
                _=>owned ? "ПКМ меняет режим. Улучшения общие для обоих." : "Сохраняет улучшения термолуча и водоплюя."
            };
            LabelOffer(description,386,180,554,18,Ice);
            if (owned) UnlockedTool();
            else LockedTool();
        }
        private void ResearchButton(Research research,string label,float x,float y,float w,float h,int size)
        {
            int level=link.Lab.Level(research);
            bool ready=link.CanPurchase(research);
            ShopButton(label,x,y,w,h,!ready ? null : ()=>{
                if (closingTerminal || !terminalActive || steam.OverlayActive || level!=link.Lab.Level(research)) return;
                if (link.PurchaseAt(research,deckEye) && link.Leader) UpdateBalance();
            },buy:ready,size:size);
        }

        private void UnlockedTool()
        {
            var lab=link.Lab;
            var selected=showing;
            if (showing==FieldTool.Duo)
            {
                ShopButton("Нагрев",243,124,268,46,()=>{showWater=false;ShowOffers();},!showWater);
                ShopButton("Полив",528,124,268,46,()=>{showWater=true;ShowOffers();},showWater);
            }
            else
            {
                LabelOffer("УЛУЧШЕНИЯ",249,124,280,18,Accent);
                LabelOffer("Цена в науке",543,124,238,17,Ice,TextAlignmentOptions.Right);
            }
            for(int i=0;i<3;i++)
            {
                float y=44-97*i;
                var item=FieldGuide.Part(selected,i);
                int n=lab.Level(item),max=CrewResearch.Limit(item);
                Paint(Box(offers,"Line",386,y+49,554,1),Line);
                LabelOffer(ToolStats[i],213,y+16,208,20,Color.white);
                string Unit(int plus)=>Number(lab.Value(item,plus,showWater))+(i==2?" %":" м");
                string stats=Unit(0);
                if (n<max) stats+="    ›    "+Unit(1);
                LabelOffer(stats,228,y-14,238,18,Ice);
                for (int k=0;k<max;k++)
                    PanelFill(Box(offers,"Level",340+k*26,y,20,10),k<n?Accent:new Color(.17f,.30f,.37f));
                if (n==max) LabelOffer("Максимум",577,y,172,18,Lagoon,TextAlignmentOptions.Center);
                else ResearchButton(item,"Улучшить    "+lab.Price(item),577,y,174,50,17);
            }
            bool active=run.Equipped==selected && run.WaterMode==showWater;
            string choice=active?"Выбрано на вылет":"Взять на вылет";
            if (selected==FieldTool.Duo) choice+=showWater?"   ·   Полив":"   ·   Нагрев";
            ShopButton(choice,386,-251,554,65,active?null:()=>{
                run.SelectTool(selected,showWater);
                ShowOffers();
            },selected:active,buy:!active,size:22);
        }

        private void LockedTool()
        {
            var lab=link.Lab;
            var key=FieldGuide.Licence(showing);
            int price=lab.Price(key);
            LabelOffer("УСЛОВИЯ ОТКРЫТИЯ",330,119,442,18,Gold);
            Paint(Box(offers,"Line",386,88,554,1),Line);
            float threshold=FieldGuide.Threshold(showing);
            bool pair=showing==FieldTool.Duo;
            if (pair)
            {
                ShopButton(lab.HasLance?"Термолуч куплен":"К термолучу",243,45,268,46,
                    ()=>BrowseTool(FieldTool.Lance),lab.HasLance,size:18);
                ShopButton(lab.HasWater?"Водоплюй куплен":"К водоплюю",528,45,268,46,
                    ()=>BrowseTool(FieldTool.Water),lab.HasWater,size:18);
            }
            if (threshold>0)
            {
                float y=pair ? -17 : 39;
                float amount=pair ? link.Progress.BiomassKg : lab.TotalMelted;
                bool met=amount>=threshold;
                LabelOffer(pair?"Выращено травы":"Растоплено льда",235,y,252,20,Ice);
                LabelOffer(FieldGuide.Volume(amount)+" / "+Number(threshold)+(pair?" кг":" м³"),530,y,264,20,
                    met?Lagoon:Color.white,TextAlignmentOptions.Right);
                PanelFill(Box(offers,"Track",386,y-30,554,11),Card);
                float progress=554*Mathf.Clamp01(amount/threshold);
                if (progress>0) PanelFill(Box(offers,"Progress",109+progress*.5f,y-30,progress,11),pair ? Lagoon : Wet);
            }
            else
            {
                LabelOffer($"1 м³ льда   +{lab.IceReward(1)}      4 м³   +{lab.IceReward(4)}      9 м³   +{lab.IceReward(9)} науки",386,37,554,20,Ice);
                LabelOffer("Первые образцы в каждой смене ценнее.",386,1,554,19,Ice);
            }
            float line=pair ? -103 : -74;
            LabelOffer("Общая наука",235,line,252,20,Ice);
            LabelOffer(lab.Science+" / "+price,531,line,262,22,lab.Science>=price?Lagoon:Gold,TextAlignmentOptions.Right);
            bool can=link.CanPurchase(key);
            LabelOffer(can ? "Все условия выполнены" : FieldGuide.Need(lab,showing,link.Progress.BiomassKg),386,-174,551,20,
                can?Lagoon:Gold,TextAlignmentOptions.Center);
            ResearchButton(key,(pair?"Объединить":"Купить для экипажа")+"    ·    "+price+" науки",386,-251,554,65,21);
        }
    }
}
