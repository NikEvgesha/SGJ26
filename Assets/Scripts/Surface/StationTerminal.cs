using LittlePlanet.UI;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Shape=LittlePlanet.UI.EclipseGlyph.Shape;

namespace LittlePlanet.PlanetSystem
{
    internal sealed partial class StationScene
    {
        private RectTransform terminalSign, offers, backdrop;
        private TMP_Text signScience, shopScience;
        private bool terminalActive, closingTerminal;
        private float zoom;
        private Pose terminalStart;
        private int lastRevision=-1, shopTab;
        private const float ShopWidth=1480, ShopHeight=820, ShopTabsWidth=890;
        private static readonly string[] ShopTitles={"Инструменты","Корабль","Экипаж","Климат"};
        private static readonly Shape[] ShopIcons={Shape.Wrench,Shape.Rocket,Shape.Crew,Shape.Wind};
        private EclipseHud.HorizonTabs shopTabs;
        private static readonly Color Line=new(.34f,.65f,.83f,.24f);
        private static readonly Color Dim=new(.52f,.67f,.77f);

        private void TerminalSign()
        {
            terminalSign=view.TerminalScreen();
            Paint(terminalSign,new Color(.024f,.062f,.11f));
            Symbol(terminalSign,Shape.Rise,0,85,80,80,Gold);
            Symbol(terminalSign,Shape.Horizon,0,48,500,9,Ice);
            var title=Caption(terminalSign,"УЛУЧШЕНИЯ",0,-4,530,48,Gold);
            title.characterSpacing=6;
            signScience=Caption(terminalSign,"",33,-88,440,44,Color.white);
            EclipseHud.ScienceIcon(signScience);
            UpdateBalance();
        }

        private void UpdateBalance()
        {
            lastRevision=link.Lab.Revision;
            signScience.text=link.Lab.Science.ToString();
            UpdateFlightPlan();
            if (terminalActive && !closingTerminal && page!=null) ShowOffers();
        }

        private void OpenTerminal()
        {
            if (page!=null || link.Aboard || !StationView.AtTerminal(deckEye)) return;
            var eye=view.Camera.transform;
            terminalStart=new Pose(eye.position,eye.rotation);
            playerView.Hide();
            focused=false;
            terminalActive=true;
            PlayLog.Event("terminal opened");
            closingTerminal=false;
            zoom=0;
            footHud.gameObject.SetActive(false);
            deckHeader.gameObject.SetActive(false);
            Cursor.lockState=CursorLockMode.None;
            Cursor.visible=true;
        }

        private void CloseTerminal()
        {
            closingTerminal=true;
            PlayLog.Event("terminal closed");
            ReleaseBench();
            ReleaseClimateView();
            offers=null;
            shopTabs=null;
            terminalSign.gameObject.SetActive(true);
            if (backdrop!=null) Destroy(backdrop.gameObject);
            ClearPage();
        }

        private void TerminalUpdate(Keyboard keys)
        {
            bool input=keys!=null && Application.isFocused && !steam.OverlayActive;
            if (input && !closingTerminal && (keys.escapeKey.wasPressedThisFrame || keys.eKey.wasPressedThisFrame))
                CloseTerminal();
            zoom=Mathf.MoveTowards(zoom,closingTerminal ? 0 : 1,Time.unscaledDeltaTime*3.4f);
            float k=Mathf.SmoothStep(0,1,zoom);
            var cam=view.Camera;
            var target=StationView.Terminal+StationView.TerminalAngle*Vector3.back*(1.35f*StationView.TerminalScale);
            cam.transform.SetPositionAndRotation(Vector3.Lerp(terminalStart.position,target,k),
                Quaternion.Slerp(terminalStart.rotation,StationView.TerminalAngle,k));
            float scale=Mathf.Min(1,Mathf.Min(canvas.rect.height/870,canvas.rect.width/1540));
            float fov=2*Mathf.Atan(.51f*canvas.rect.height/(ShopHeight*scale*1.315f))*Mathf.Rad2Deg;
            cam.fieldOfView=Mathf.Lerp(Expedition.Fov,fov,k);
            if (closingTerminal && zoom<=0)
            {
                terminalActive=false;
                PlaceDeckCamera();
                deckHeader.gameObject.SetActive(true);
                lastCount=0;
                return;
            }
            if (zoom<1 || closingTerminal) return;
            if (page==null) MakeShop();
            page.localScale=Vector3.one*scale;
            if (lastRevision!=link.Lab.Revision) UpdateBalance();
            if (input && keys.tabKey.wasPressedThisFrame)
                SelectTab((shopTab+(keys.shiftKey.isPressed ? ShopTitles.Length-1 : 1))%ShopTitles.Length);
            shopTabs.Layout(shopTab,ShopTabsWidth,Time.unscaledDeltaTime);
            if (shopTab==0)
            {
                if (input) BenchInput(keys);
                RevealTool();
            }
            else if (shopTab==3) ClimateUpdate(input ? keys : null);
        }

        private void MakeShop()
        {
            terminalSign.gameObject.SetActive(false);
            backdrop=Box(canvas,"Terminal shade",0,0,0,0);
            backdrop.anchorMin=Vector2.zero;
            backdrop.anchorMax=Vector2.one;
            Paint(backdrop,new Color(.002f,.01f,.025f,.76f),true);
            page=Box(canvas,"Улучшения",0,0,ShopWidth,ShopHeight);
            PanelFill(page,new Color(.027f,.07f,.109f),true);
            Symbol(page,Shape.Cog,-676,357,48,48,Gold);
            Caption(page,"МАСТЕРСКАЯ",-509,357,250,29,Color.white,TextAlignmentOptions.Left).characterSpacing=4;
            shopScience=Caption(page,"",556,357,272,26,Gold,TextAlignmentOptions.Right);
            shopScience.enableAutoSizing=true;
            shopScience.fontSizeMin=19;
            shopScience.fontSizeMax=26;
            // Purchases and tool changes rebuild offers. Keep the horizon alive
            // for the lifetime of the page, including mid-transition refreshes.
            var bar=Box(page,"Workshop horizon",54,345,ShopTabsWidth,1);
            shopTabs=new EclipseHud.HorizonTabs(bar,face,ShopTitles,ShopIcons,SelectTab,workshopAccent:Lagoon);
            shopTabs.Layout(shopTab,ShopTabsWidth,0,true);
            Paint(Box(page,"Divider",0,-330,1400,1),Line);
            Choice("Выйти    Esc",598,-369,206,CloseTerminal,false,page);
            UpdateBalance();
        }

        private void SelectTab(int index)
        {
            if (shopTab==index) return;
            if (shopTab==3) ReleaseClimateView();
            shopTab=index;
            ShowOffers();
        }

        private void ShowOffers()
        {
            if (offers!=null)
            {
                offers.gameObject.SetActive(false);
                Destroy(offers.gameObject);
            }
            offers=Box(page,"Offers",0,0,ShopWidth,ShopHeight);
            offers.gameObject.SetActive(false);
            shopScience.text="Наука    "+link.Lab.Science;
            string help=shopTab switch
            {
                3=>"A / D   Обзор зон        W / S   Выбор улучшения        Enter   Купить",
                1=>"Цены указаны в науке. Улучшения корабля действуют для всего экипажа.",
                _=>"Покупки общие для экипажа. На вылет каждый берёт свой инструмент."
            };
            LabelOffer("Tab   Вкладки        "+help,-126,-369,1146,18,Ice);
            if (shopTab==3) ClimateOffers();
            else if (shopTab==2) CrewOffers();
            else if (shopTab==1) ShipOffers();
            else ToolBench();
            offers.gameObject.SetActive(true);
        }

        private void CrewOffers()
        {
            bool water=link.Progress.HasWater;
            LabelOffer("Подготовка экипажа",-168,230,830,32,Color.white);
            LabelOffer("Продлите смену или увеличьте награду для всего экипажа.",-168,181,830,20,Ice);
            Offer(Research.Duration,"Длительность смены",0,95,1160);
            Offer(Research.Sprint,"Скорость бега",0,-4,1160);
            Offer(Research.Bonus,"Бонус за лёд и озеленение",0,-103,1160);
            if (!water)
            {
                Paint(Box(offers,"Rule",0,-166,1160,1),Line);
                LabelOffer(PlanetLayout.Active.HasWater ? "Сканер воды   ·   "+FieldGuide.ScanGoal(link.Lab,link.Progress.Melted)
                    : "На этой карте нет водоёмов. Для полива почвы хватит водоплюя.",0,-212,1160,20,Ice);
            }
            else if (link.Lab.HasScanner)
                Offer(Research.ScanRadius,"Радиус сканера   ·   T",0,-202,1160);
            else
            {
                Paint(Box(offers,"Rule",0,-166,1160,1),Line);
                LabelOffer("Сканер воды",-340,-191,480,19,Gold);
                LabelOffer("T   Поиск воды подо льдом   ·   "+Number(link.Lab.Value(Research.ScanRadius))+" м",
                    -280,-218,600,17,Ice);
                PriceButton(Research.Scanner,469,-202,222);
            }
        }

        private string Stat(Research item,int offset)
        {
            if (item==Research.Duration) return (link.Duration+offset*CrewResearch.ExtraSeconds)+" с";
            float value=link.Lab.Value(item,offset);
            if (item==Research.Sprint || item==Research.Bonus) return "+"+Number(value)+" %";
            if (item==Research.LancePower || item==Research.BurnerPower) return Number(value)+" %";
            return Number(value)+" м";
        }

        private void Offer(Research item,string title,float x,float y,float width,bool locked=false)
        {
            int level=link.Lab.Level(item);
            bool full=level==CrewResearch.Limit(item);
            float left=x-width/2, right=x+width/2;
            Paint(Box(offers,"Rule",x,y+36,width,1),Line);
            Caption(offers,title,left+150,y+10,300,19,locked ? Dim : Color.white,TextAlignmentOptions.Left);
            string value=Stat(item,0);
            if (!locked && !full) value+="    ›    "+Stat(item,1);
            Caption(offers,value,left+130,y-15,260,17,Ice,TextAlignmentOptions.Left);
            if (locked) return;
            for (int i=0;i<CrewResearch.Limit(item);i++)
                Paint(Box(offers,"Level",right-238+19*i,y,14,4),i<level ? Gold : Line);
            if (full) Caption(offers,"Максимум",right-65,y,130,17,Ice);
            else PriceButton(item,right-65,y,130);
        }

        private void PriceButton(Research item,float x,float y,float width)
        {
            bool available=link.CanPurchase(item);
            int level=link.Lab.Level(item);
            bool unlock=item==Research.Scanner;
            string title=(unlock ? "Открыть    " : "")+link.Lab.Price(item);
            var label=Choice(title,x,y,width,()=>{
                if (!terminalActive || closingTerminal || steam.OverlayActive || level!=link.Lab.Level(item)) return;
                if (link.PurchaseAt(item,deckEye) && link.Leader) UpdateBalance();
            },available,offers);
            var button=label.transform.parent.GetComponent<Button>();
            button.interactable=available;
            if (!available) label.color=Dim;
            if (unlock)
            {
                Caption(button.transform,"Открыть",-42,0,123,19,label.color);
                label.text=link.Lab.Price(item).ToString();
                label.rectTransform.sizeDelta=new Vector2(62,34);
                label.rectTransform.anchoredPosition=new Vector2(74,0);
            }
            else label.rectTransform.anchoredPosition=new Vector2(16,0);
            EclipseHud.ScienceIcon(label);
        }
    }
}
