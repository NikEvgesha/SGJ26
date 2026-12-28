using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using Shape=LittlePlanet.UI.EclipseGlyph.Shape;

namespace LittlePlanet.PlanetSystem
{
    internal sealed partial class StationScene
    {
        private static readonly Research[] ClimateRows={
            Research.ThermalFleet,Research.SeederFleet,Research.Climate,Research.Poles
        };
        private static readonly Color Leaf=new(.58f,.95f,.63f);
        private int climateRow, climateSite=-1, climateCrew;
        private Camera climateCamera;
        private RenderTexture climateView;
        private byte[] climateMap;
        private int renderedSite=-1;

        internal static string ClimatePercent(float ratio)
        {
            // Never show a milestone before the host has accepted its gate.
            int units=Mathf.FloorToInt(Mathf.Clamp01(ratio)*10000);
            if (ratio>0 && units==0) return "<0,01 %";
            return Number(units/100f)+" %";
        }

        // The orbital shader's sun is in world space. Turn each site into
        // the light only while exposing the thumbnail, then restore the
        // station globe. Browsing never changes the shuttle destination.
        private RenderTexture ClimatePlanet()
        {
            if (climateCamera==null)
            {
                climateCamera=new GameObject("Survey camera").AddComponent<Camera>();
                climateCamera.transform.SetParent(transform,false);
                climateCamera.enabled=false;
                climateCamera.allowHDR=false;
                climateCamera.useOcclusionCulling=false;
                climateCamera.clearFlags=CameraClearFlags.SolidColor;
                climateCamera.backgroundColor=Color.clear;
                climateCamera.orthographic=true;
                climateView=new RenderTexture(512,512,24,RenderTextureFormat.ARGB32)
                    {name="Climate survey",antiAliasing=4,filterMode=FilterMode.Bilinear};
            }
            if (renderedSite==climateSite && climateMap==link.GlobeMap && climateView.IsCreated())
                return climateView;
            view.ApplyGlobeMap(link.GlobeMap);
            var globe=view.Globe;
            var axis=link.Sites.Normal(climateSite);
            float radius=globe.lossyScale.x*1.15f;
            var north=Mathf.Abs(axis.y)>.999f ? Vector3.forward : Vector3.up;
            climateCamera.transform.SetPositionAndRotation(globe.position+Vector3.forward*radius*2,
                Quaternion.Euler(0,180,0));
            climateCamera.orthographicSize=radius;
            climateCamera.nearClipPlane=radius*.95f;
            climateCamera.farClipPlane=radius*3.05f;
            climateCamera.aspect=1;
            var previous=RenderTexture.active;
            var orientation=globe.rotation;
            try
            {
                globe.rotation=Quaternion.Inverse(Quaternion.LookRotation(axis,north));
                climateCamera.targetTexture=climateView;
                climateCamera.Render();
                climateMap=link.GlobeMap;
                renderedSite=climateSite;
            }
            finally
            {
                globe.rotation=orientation;
                climateCamera.targetTexture=null;
                RenderTexture.active=previous;
            }
            return climateView;
        }

        private void ReleaseClimateView()
        {
            if (climateCamera!=null) Destroy(climateCamera.gameObject);
            if (climateView!=null) { climateView.Release(); Destroy(climateView); }
            climateCamera=null;
            climateView=null;
            climateMap=null;
            climateSite=renderedSite=-1;
        }

        private void SurveyStep(int delta)
        {
            climateSite=(climateSite+link.Sites.Count+delta)%link.Sites.Count;
            ShowOffers();
        }

        private void ClimateUpdate(Keyboard keys)
        {
            if (climateCrew!=link.PlayerCount || climateMap!=link.GlobeMap || !climateView.IsCreated())
                ShowOffers();
            if (keys==null) return;
            if (keys.leftArrowKey.wasPressedThisFrame || keys.aKey.wasPressedThisFrame) SurveyStep(-1);
            else if (keys.rightArrowKey.wasPressedThisFrame || keys.dKey.wasPressedThisFrame) SurveyStep(1);
            else if (keys.upArrowKey.wasPressedThisFrame || keys.wKey.wasPressedThisFrame)
            {
                climateRow=(climateRow+ClimateRows.Length-1)%ClimateRows.Length;
                ShowOffers();
            }
            else if (keys.downArrowKey.wasPressedThisFrame || keys.sKey.wasPressedThisFrame)
            {
                climateRow=(climateRow+1)%ClimateRows.Length;
                ShowOffers();
            }
            else if (keys.enterKey.wasPressedThisFrame || keys.numpadEnterKey.wasPressedThisFrame)
            {
                var item=ClimateRows[climateRow];
                BuyClimate(item,link.Lab.Level(item));
            }
        }

        private void BuyClimate(Research item,int level)
        {
            if (closingTerminal || !terminalActive || shopTab!=3 || steam.OverlayActive ||
                level!=link.Lab.Level(item) || !link.CanPurchase(item)) return;
            climateRow=System.Array.IndexOf(ClimateRows,item);
            if (link.PurchaseAt(item,deckEye) && link.Leader) UpdateBalance();
        }

        private TMP_Text ClimateText(string text,float x,float y,float width,int size,Color tint,
            TextAlignmentOptions align=TextAlignmentOptions.Left)
        {
            var label=LabelOffer(text,x,y,width,size,tint,align);
            label.enableAutoSizing=true;
            label.fontSizeMax=size;
            label.fontSizeMin=Mathf.Min(size,15);
            return label;
        }

        private void ClimateOffers()
        {
            if (climateSite<0)
            {
                climateSite=link.LandingIndex;
                var tip=ClimatePlan.Suggest(link);
                climateRow=tip.HasValue ? Mathf.Max(0,System.Array.IndexOf(ClimateRows,tip.Value)) : 0;
            }
            climateCrew=link.PlayerCount;
            var progress=link.Progress;
            var sites=link.Sites;
            const float x=-444;
            PanelFill(Box(offers,"Survey",x,-12,512,596),Tray);
            string heading=progress.Complete ? "Планета ожила" : "Обзор планеты";
            LabelOffer(heading,x-60,243,326,26,progress.Complete ? Leaf : Color.white).fontStyle=FontStyles.Bold;
            LabelOffer(Number(progress.TemperatureC,"0.0")+" °C",x+155,243,132,22,Gold,TextAlignmentOptions.Right);
            ShopImage(ClimatePlanet(),x,102,238,238);
            ShopButton("<",x-190,104,52,62,()=>SurveyStep(-1),size:28);
            ShopButton(">",x+190,104,52,62,()=>SurveyStep(1),size:28);
            string place=sites.Name(climateSite)+"   ·   "+SurfaceBiome.Name(sites.Normal(climateSite));
            ClimateText(place,x,-35,458,21,Color.white,TextAlignmentOptions.Center);
            bool open=climateSite<link.OpenSites;
            string status=open ? "Высадка доступна" : climateSite>=sites.BaseCount
                ? "Откройте полюса" : "Улучшите навигацию корабля";
            ClimateText(status,x,-65,444,17,open ? Lagoon : Gold,TextAlignmentOptions.Center);
            Paint(Box(offers,"Divider",x,-96,446,1),Line);
            Gauge("Растоплено льда",progress.Melted,-133,Wet);
            Gauge("Озеленено суши",progress.Green,-209,Leaf);
            string scope=link.Lab.Level(Research.Poles)>0 ? "Вся планета" : "Экваториальный пояс";
            ClimateText("Зона работ    ·    "+scope,x,-277,446,18,Ice,TextAlignmentOptions.Center);

            ClimateText($"Базовая мощность дронов   ·   В экипаже {climateCrew}",
                268,267,848,21,Color.white,TextAlignmentOptions.Center).fontStyle=FontStyles.Bold;
            ClimateText($"+{ClimatePlan.ManualBoost} % за смену, если вместе растопите {ClimatePlan.ManualIce} м³ льда или вырастите {ClimatePlan.ManualGrowth} кг растений",
                268,235,848,18,Gold,TextAlignmentOptions.Center);
            for (int i=0;i<ClimateRows.Length;i++) ClimateRow(i,152-i*132);

            void Gauge(string title,float value,float y,Color tint)
            {
                LabelOffer(title,x-67,y,312,20,Color.white);
                LabelOffer(ClimatePercent(value),x+153,y,140,22,tint,TextAlignmentOptions.Right);
                PanelFill(Box(offers,"Track",x,y-27,446,9),Card);
                if (value<=0) return;
                float width=446*Mathf.Clamp01(value);
                PanelFill(Box(offers,"Progress",x-223+width*.5f,y-27,width,9),tint);
            }
        }

        private void ClimateRow(int row,float y)
        {
            var item=ClimateRows[row];
            var lab=link.Lab;
            int rank=lab.Level(item),max=CrewResearch.Limit(item);
            bool full=rank==max;
            bool heat=item==Research.ThermalFleet, seeding=item==Research.SeederFleet;
            bool poles=item==Research.Poles;
            var icon=heat ? Shape.Flame : seeding ? Shape.Seedling : poles ? Shape.Snowflake : Shape.Wind;
            var tint=heat ? Flare : seeding ? Leaf : poles ? Wet : Lagoon;
            PanelFill(Box(offers,item.ToString(),268,y,864,124),row==climateRow ? Picked : Tray);
            if (row==climateRow) Paint(Box(offers,"Selected",-161,y,5,96),tint);
            Symbol(offers,icon,-113,y+5,64,64,tint);
            ClimateText(ClimatePlan.Name(item),96,y+34,332,24,Color.white).fontStyle=FontStyles.Bold;
            for(int i=0;i<max;i++)
                PanelFill(Box(offers,"Rank",396-25*(max-i-1),y+34,19,9),i<rank ? tint : new Color(.23f,.37f,.44f));
            LabelOffer($"{rank} / {max}",441,y+34,60,17,Ice,TextAlignmentOptions.Right);
            string what=heat ? "В конце смены дроны растапливают лёд." :
                seeding ? "В конце смены дроны засевают открытую сушу." :
                poles ? (link.Sites.HasPoles ? "Полярные высадки и работы на всей планете." :
                    "Работы на всей планете, включая полюса.") :
                "Чем зеленее суша, тем эффективнее оба флота.";
            ClimateText(what,197,y+1,534,18,Ice);
            string stat=Effect(0);
            if (!full) stat+="   ›   "+Effect(1);
            if (heat || seeding) stat+=heat ? " м³ за смену" : " кг за смену";
            if (item==Research.Climate) stat+=" к работе дронов";
            ClimateText(stat,119,y-33,378,19,tint);
            if (full)
            {
                ClimateText(poles ? "Открыто" : "Максимум",576,y,192,19,tint,TextAlignmentOptions.Center);
                return;
            }
            int price=lab.Price(item);
            bool available=link.CanPurchase(item);
            string caption=poles ? "Открыть" : (rank>0 ? "Улучшить" : "Купить")+"    "+price;
            string condition=ClimatePlan.Lock(link,item);
            if (string.IsNullOrEmpty(condition) && !available && price>lab.Science)
                condition="Не хватает "+(price-lab.Science);
            ShopButton(caption,576,y+10,198,50,available ? ()=>BuyClimate(item,rank) : null,buy:available,size:18);
            if (!string.IsNullOrEmpty(condition))
                ClimateText(condition,499,y-33,354,17,Gold,TextAlignmentOptions.Right);

            string Effect(int offset)
            {
                if (poles) return rank+offset==0 ? "Экватор" : "Вся планета";
                if (!heat && !seeding) return "+"+((rank+offset)*ClimatePlan.BoostPerRank)+" %";
                return Number(ClimatePlan.Output(link,item,offset)*ClimatePlan.Team(climateCrew),"0");
            }
        }
    }
}
