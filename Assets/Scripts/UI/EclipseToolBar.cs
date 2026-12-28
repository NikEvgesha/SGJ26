using LittlePlanet.PlanetSystem;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Shape = LittlePlanet.UI.EclipseGlyph.Shape;

namespace LittlePlanet.UI
{
    internal sealed partial class EclipseHud
    {
        private static readonly Color HeatAim=new(1,.68f,.32f), WaterAim=new(.34f,.92f,1);
        private FieldStudio toolStudio;
        private readonly ToolSlot[] toolSlots=new ToolSlot[FieldGuide.Count];
        private RectTransform toolOverlay,toolBar;
        private TMP_Text cycleHelp,duoHelp,walkHelp,runHelp,snowHelp;
        private EclipseGlyph aimMode;
        private float surfaceHudWidth;
        private int shownTool=-1;
        private bool shownWater;

        private sealed class ToolSlot
        {
            internal Image surface,edge;
            internal RawImage picture;
            internal TMP_Text key,name;
            internal GameObject padlock;
            internal int state=-1;
        }

        private void MakeToolBar()
        {
            toolStudio=new FieldStudio(planet.transform);
            toolOverlay=Rect(root,"Field controls",Middle,0,0,0,0);
            toolOverlay.anchorMin=Vector2.zero;
            toolOverlay.anchorMax=Vector2.one;
            toolBar=Rect(toolOverlay,"Tools",Bottom,0,94,552,68);
            // The scanner's lower pointer can reach y=130. Leave its entire
            // travel clear, including the tip, and keep y=0..55 for action text.
            for (int i=0;i<toolSlots.Length;i++)
            {
                string name=FieldGuide.Name((FieldTool)i);
                var tile=Rect(toolBar,name,Middle,139*(i-1.5f),0,132,68);
                var slot=toolSlots[i]=new ToolSlot();
                slot.surface=Draw<Image>(tile,Ink);
                slot.edge=Draw<Image>(Rect(tile,"Selection",Middle,0,32.5f,132,3),Halo);
                slot.picture=Draw<RawImage>(Rect(tile,"Model",Middle,0,9,78,48.75f),Color.white);
                slot.key=Label(tile,Middle,-51,12,23,19,(i+1).ToString());
                slot.name=Label(tile,Middle,0,-19,127,16,name);
                var padlock=Rect(tile,"Locked",Middle,50,12,16,20);
                Glyph(padlock,Shape.Ring,0,2,11,11,Halo);
                Draw<Image>(Rect(padlock,"Body",Middle,0,-3,14,10),Halo);
                Draw<Image>(Rect(padlock,"Keyhole",Middle,0,-3,2,4),Ink);
                slot.padlock=padlock.gameObject;
            }
            var left=Vector2.zero;
            cycleHelp=Label(toolOverlay,left,225,104,330,19,"Колесо мыши   ·   сменить инструмент",TextAlignmentOptions.Left);
            walkHelp=Label(toolOverlay,left,258,68,396,17,"WASD  движение     Пробел  прыжок",TextAlignmentOptions.Left,2);
            runHelp=Label(toolOverlay,left,258,41,396,17,"Shift  бег     Ctrl  присесть     C  камера",TextAlignmentOptions.Left,2);
            snowHelp=Label(toolOverlay,left,258,142,396,17,"B  снежный шар     V  поднять",TextAlignmentOptions.Left,2);
            snowHelp.color=walkHelp.color=runHelp.color=Halo;
            duoHelp=Label(toolOverlay,new(1,0),-222,99,320,19,"",TextAlignmentOptions.Right);
            duoHelp.enabled=false;
            hint.enableAutoSizing=true;
            hint.fontSizeMin=15;
            hint.fontSizeMax=22;
            Glyph(toolOverlay,Shape.Dot,0,0,34,34,new(.015f,.04f,.06f,.76f));
            reticle=Glyph(toolOverlay,Shape.Dot,0,0,34,34,Silver);
            reticle.rectTransform.localScale=Vector3.one*.62f;
            aimMode=Glyph(toolOverlay,Shape.Flame,0,22,54,54,HeatAim);
            aimMode.rectTransform.localScale=Vector3.one*.49f;
            toolOverlay.gameObject.SetActive(false);
        }

        private void LayoutToolBar(float width)
        {
            surfaceHudWidth=width;
            bool compact=width<1530;
            walkHelp.enabled=runHelp.enabled=!compact;
            float inset=compact ? 26 : 60;
            // Side columns are flexible and never extend beneath the thumbnails.
            float barWidth=Mathf.Clamp(width-664,416,552);
            toolBar.localScale=Vector3.one*(barWidth/552);
            float side=Mathf.Min(380,(width-barWidth)*.5f-inset-12);
            void Place(TMP_Text text,bool left,float y)
            {
                if (text==null) return;
                text.enableAutoSizing=true;
                text.fontSizeMin=14;
                text.fontSizeMax=20;
                var box=text.rectTransform;
                box.sizeDelta=new Vector2(side,32);
                box.anchoredPosition=new Vector2((left?1:-1)*(inset+side*.5f),y);
            }
            cycleHelp.text=compact ? "Колесо мыши   ·   выбор" : "Колесо мыши   ·   сменить инструмент";
            Place(cycleHelp,true,compact ? 94 : 104);
            Place(snowHelp,true,compact ? 61 : 140);
            Place(duoHelp,false,compact ? 111 : 99);
            Place(scannerHint,false,compact ? 78 : 54);
            hint.rectTransform.anchoredPosition=new Vector2(0,30);
            hint.rectTransform.sizeDelta=new Vector2(Mathf.Min(920,width-(compact ? 58 : 936)),38);
        }

        private void UpdateToolBar()
        {
            bool visible=run.Link.Target==Stage.Planet && surface.Ready && !planet.MenuOpen &&
                         !surface.Steam.OverlayActive && !InFlight;
            if (toolOverlay.gameObject.activeSelf!=visible) toolOverlay.gameObject.SetActive(visible);
            if (!visible) return;
            float width=root.rect.width;
            if (width!=surfaceHudWidth) LayoutToolBar(width);

            var lab=run.Link.Lab;
            var current=surface.ActiveTool;
            bool wet=surface.WaterMode;
            Color accent=wet ? WaterAim : HeatAim;
            if (shownTool!=(int)current || shownWater!=wet)
            {
                shownTool=(int)current;
                shownWater=wet;
                aimMode.shape=wet ? Shape.Drop : Shape.Flame;
                aimMode.SetVerticesDirty();
                duoHelp.enabled=current==FieldTool.Duo;
                duoHelp.color=accent;
                duoHelp.text=wet ? "Полив    ·    ПКМ  нагрев" : "Нагрев    ·    ПКМ  полив";
            }
            aimMode.enabled=snowHelp.enabled=!surface.UsingBall;
            aimMode.color=surface.CanHeat ? accent : Muted;
            reticle.color=surface.Firing ? accent : surface.CanHeat ? Color.white : Muted;
            for (int i=0;i<toolSlots.Length;i++)
            {
                var slot=toolSlots[i];
                var tool=(FieldTool)i;
                bool selected=tool==current;
                bool open=lab.HasTool(tool);
                // Icon() caches each rank and recreates a lost RenderTexture.
                var icon=toolStudio.Icon(tool,lab.Rank(tool));
                if (slot.picture.texture!=icon) slot.picture.texture=icon;
                int state=selected ? (wet ? 3 : 2) : open ? 1 : 0;
                if (state==slot.state) continue;
                slot.state=state;
                slot.padlock.SetActive(!open);
                slot.key.color=slot.name.color=selected ? accent : open ? Silver : Muted;
                slot.picture.color=open ? Color.white : new Color(.55f,.63f,.72f,.62f);
                slot.edge.enabled=selected;
                slot.edge.color=accent;
                slot.surface.color=selected ? Color.Lerp(Ink,accent,.17f) :
                    new Color(.03f,.073f,.096f,open ? .87f : .63f);
            }
        }
    }
}
