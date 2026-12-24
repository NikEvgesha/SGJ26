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
        private EclipseHud.HorizonTabs shopTabs;
        private bool terminalActive, closingTerminal;
        private float zoom;
        private Pose terminalStart;
        private int lastRevision=-1, shopTab;
        private const float ShopWidth=1100, ShopHeight=668;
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
            if (shopTabs!=null) ShowOffers();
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
            shopTabs=null;
            offers=null;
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
            float scale=Mathf.Min(1,Mathf.Min(canvas.rect.height/710,canvas.rect.width/1160));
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
            if (shopTabs==null) MakeShop();
            page.localScale=Vector3.one*scale;
            if (lastRevision!=link.Lab.Revision) UpdateBalance();
            shopTabs.Layout(shopTab,ShopWidth,Time.unscaledDeltaTime);
        }

        private void MakeShop()
        {
            terminalSign.gameObject.SetActive(false);
            backdrop=Box(canvas,"Terminal shade",0,0,0,0);
            backdrop.anchorMin=Vector2.zero;
            backdrop.anchorMax=Vector2.one;
            Paint(backdrop,new Color(.002f,.01f,.025f,.86f),true);
            page=Box(canvas,"Улучшения",0,0,ShopWidth,ShopHeight);
            Paint(page,new Color(.018f,.045f,.082f),true);
            Caption(page,"УЛУЧШЕНИЯ", -299,283,400,25,Color.white,TextAlignmentOptions.Left).characterSpacing=6;
            shopScience=Caption(page,"",310,283,378,28,Color.white,TextAlignmentOptions.Right);
            EclipseHud.ScienceIcon(shopScience);
            var bar=Box(page,"Horizon",0,118,ShopWidth,1);
            shopTabs=new EclipseHud.HorizonTabs(bar,face,
                new[]{"Плавление","Озеленение","Экипаж"},new[]{Shape.Flame,Shape.Seedling,Shape.Crew},SelectTab,iconsOnly:true);
            shopTabs.Layout(shopTab,ShopWidth,0,true);
            Paint(Box(page,"Footer",0,-237,1000,1),Line);
            Caption(page,"Общий баланс   ·   Улучшения для всего экипажа",-140,-284,716,17,Ice,TextAlignmentOptions.Left);
            Choice("Esc    Выйти",396,-284,206,CloseTerminal);
            UpdateBalance();
        }

        private void SelectTab(int index)
        {
            if (shopTab==index || shopTabs==null) return;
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
            shopScience.text=link.Lab.Science.ToString();
            if (shopTab==1) return;
            if (shopTab==2)
            {
                bool water=link.Progress.HasWater;
                float top=water ? 35 : 13, step=water ? 72 : 91;
                Offer(Research.Duration,"Длительность смены",0,top,998);
                Offer(Research.Sprint,"Скорость бега",0,top-step,998);
                Offer(Research.Bonus,"Бонус к награде",0,top-2*step,998);
                if (!water) return;
                float y=top-3*step;
                if (link.Lab.HasScanner)
                    Offer(Research.ScanRadius,"Радиус сканера   ·   T",0,y,998);
                else
                {
                    Paint(Box(offers,"Rule",0,y+36,998,1),Line);
                    Caption(offers,"Сканер воды",-259,y+10,480,19,Gold,TextAlignmentOptions.Left);
                    Caption(offers,"T   Поиск воды подо льдом   ·   "+Number(link.Lab.Value(Research.ScanRadius))+" м",
                        -199,y-15,600,17,Ice,TextAlignmentOptions.Left);
                    PriceButton(Research.Scanner,388,y,222);
                }
                return;
            }
            Paint(Box(offers,"Divider",0,-76,1,262),Line);
            ToolColumn(false,-264);
            ToolColumn(true,264);
        }

        private void ToolColumn(bool lance,float x)
        {
            bool locked=lance && !link.Lab.HasLance;
            Caption(offers,lance ? "ТЕРМОЛУЧ" : "ГОРЕЛКА",x-93,36,284,21,Gold,TextAlignmentOptions.Left).characterSpacing=4;
            if (locked) PriceButton(Research.Lance,x+124,36,222);
            else Caption(offers,lance ? "Клавиша  2" : "Клавиша  1",x+139,36,192,16,Ice,TextAlignmentOptions.Right);
            Offer(lance ? Research.LanceRadius : Research.BurnerRadius,"Радиус плавления",x,-32,470,locked);
            Offer(lance ? Research.LanceReach : Research.BurnerReach,"Дальность",x,-107,470,locked);
            Offer(lance ? Research.LancePower : Research.BurnerPower,"Мощность",x,-182,470,locked);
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
            bool unlock=item is Research.Lance or Research.Scanner;
            string title=(unlock ? "Открыть    " : "")+link.Lab.Price(item);
            var label=Choice(title,x,y,width,()=>{
                if (shopTabs==null || steam.OverlayActive || level!=link.Lab.Level(item)) return;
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
