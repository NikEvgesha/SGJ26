using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Shape = LittlePlanet.UI.EclipseGlyph.Shape;

namespace LittlePlanet.UI
{
    internal sealed partial class EclipseHud
    {
        internal sealed class HorizonTabs
        {
            private readonly RectTransform toolbar,horizon;
            private readonly bool iconsOnly;
            private readonly Color? workshopAccent;
            private bool Workshop => workshopAccent.HasValue;
            private float ButtonCentre => Workshop ? 7 : iconsOnly ? 41 : 15;
            private int selected=-1;
            private float width;
            private int hover=-1;
            internal int Hover => hover;
            private EclipseGlyph highlight;
            private RectTransform glint;
            private int glintTool;
            private bool departing;
            private float glintAngle, departureAngle, departureAlpha, phaseTime;
            private const float SetSeconds=.32f, RiseSeconds=.22f, HiddenSeconds=.04f;
            // The entire 42-unit halo must pass below the line before we change orbits.
            private const float BelowHorizon=.5f;
            private readonly RectTransform[] tools;
            private readonly EclipseGlyph[] rings,symbols;
            private readonly TMP_Text[] labels;
            private readonly CanvasGroup[] groups;

            internal HorizonTabs(RectTransform bar,TMP_FontAsset face,string[] titles,Shape[] icons,System.Action<int> select,
                bool iconsOnly=false,Color? workshopAccent=null)
            {
                this.iconsOnly=iconsOnly;
                this.workshopAccent=workshopAccent;
                tools=new RectTransform[titles.Length];
                rings=new EclipseGlyph[titles.Length];
                symbols=new EclipseGlyph[titles.Length];
                labels=new TMP_Text[titles.Length];
                groups=new CanvasGroup[titles.Length];
                toolbar=bar;
                horizon=Glyph(toolbar,Shape.Horizon,0,0,1920,10,Halo).rectTransform;
                highlight=HorizonEffect(Shape.Glow,above:false,670,176,
                    Workshop ? Color.Lerp(workshopAccent.Value,Color.white,.32f) : Halo);
                if (Workshop) highlight.rectTransform.localScale=new Vector3(.53f,.56f,1);
                for (int i=0;i<tools.Length;i++) MakeTool(i,titles[i],icons[i],face,select);
                glint=HorizonEffect(Shape.Glint,above:true,270,270,Color.white).rectTransform;
            }

            private EclipseGlyph HorizonEffect(Shape shape,bool above,float w,float h,Color color)
            {
                var strip=Rect(toolbar,above ? "Above horizon" : "Below horizon",Middle,0,0,0,h/2);
                strip.pivot=above ? Bottom : new Vector2(.5f,1);
                strip.anchorMin=new(0,.5f);
                strip.anchorMax=new(1,.5f);
                strip.gameObject.AddComponent<RectMask2D>();
                var effect=Glyph(strip,shape,0,0,w,h,color);
                effect.rectTransform.anchorMin=effect.rectTransform.anchorMax=strip.pivot;
                return effect;
            }

            private void MakeTool(int i,string title,Shape icon,TMP_FontAsset face,System.Action<int> select)
            {
                var r=tools[i]=Rect(toolbar,title,Middle,0,15,320,176);
                groups[i]=r.gameObject.AddComponent<CanvasGroup>();
                var button=ButtonAt(r,()=>select(i));
                button.Hover=over=>hover=over ? i : hover==i ? -1 : hover;
                rings[i]=Glyph(r,Shape.Ring,0,-ButtonCentre,125,115,Color.white);
                var symbol=symbols[i]=Glyph(r,icon,0,(Workshop ? 18 : 33)-ButtonCentre,60,60,Color.white);
                if (Workshop) symbol.rectTransform.localScale=Vector3.one*.53f;
                if (iconsOnly) return;
                var label=labels[i]=Draw<TextMeshProUGUI>(Rect(r,"Label",Middle,0,
                    Workshop ? -22-ButtonCentre : -57,Workshop ? 174 : 320,40),Color.white);
                if (face!=null) label.font=face;
                label.fontSize=Workshop ? 20 : 24;
                label.characterSpacing=Workshop ? 1 : 6;
                label.textWrappingMode=TextWrappingModes.NoWrap;
                label.alignment=TextAlignmentOptions.Center;
                label.text=Workshop ? title : $"{i+1}   {title}";
            }

            internal void Layout(int active,float w,float dt,bool snap=false)
            {
                bool resized=snap || !Mathf.Approximately(w,width);
                if (resized)
                {
                    width=w;
                    float spread=Workshop ? w/(tools.Length+1) : Mathf.Min(440,w*0.285f);
                    toolbar.sizeDelta=new Vector2(w,1);
                    horizon.sizeDelta=new(w,10);
                    for (int i=0;i<tools.Length;i++)
                    {
                        tools[i].anchoredPosition=new((i-(tools.Length-1)*.5f)*spread,ButtonCentre);
                        tools[i].sizeDelta=new(Mathf.Min(320,spread-4),Workshop ? 92 : iconsOnly ? 116 : 176);
                    }
                }

                if (Workshop && selected!=active)
                {
                    selected=active;
                    for (int i=0;i<tools.Length;i++)
                    {
                        var tint=i==active ? workshopAccent.Value : Halo;
                        symbols[i].color=tint;
                        if (labels[i]!=null) labels[i].color=tint;
                    }
                }
                bool moving=snap || departing || active!=glintTool || phaseTime<RiseSeconds;
                if (moving) AdvanceGlint(active,dt,snap);
                float t=snap ? 1 : 1-Mathf.Exp(-16*dt);
                for (int i=0;i<tools.Length;i++)
                {
                    bool on=i==active || (departing && i==glintTool);
                    float k=on ? 1 : i==hover ? 0.84f : 0.44f;
                    var arc=rings[i];
                    float a=Mathf.Lerp(arc.color.a,k,t);
                    if (Mathf.Abs(a-k)<.003f) a=k;
                    if (arc.color.a==a && !snap) continue;
                    var stroke=Workshop ? Color.Lerp(Halo,workshopAccent.Value,a) : Color.white;
                    stroke.a=a;
                    arc.color=stroke;
                    float diameter=Workshop ? Mathf.Lerp(57,98,a) :
                        Mathf.Lerp(iconsOnly ? 96 : 70,2*EclipseGlyph.RingRadius,a);
                    arc.rectTransform.sizeDelta=new Vector2(diameter,115);
                    groups[i].alpha=0.68f+0.32f*a;
                }
                if (!moving && !resized) return;
                glint.anchoredPosition=new(tools[glintTool].anchoredPosition.x,0);
                // Change the glow's anchor only while the glint is below the horizon.
                highlight.rectTransform.anchoredPosition=glint.anchoredPosition;
                highlight.canvasRenderer.SetAlpha(departing
                    ? Mathf.SmoothStep(departureAlpha,0,phaseTime/(SetSeconds-HiddenSeconds))
                    : Mathf.SmoothStep(0,1,(phaseTime-HiddenSeconds)/(RiseSeconds-HiddenSeconds)));
                glint.localRotation=Quaternion.Euler(0,0,(glintAngle-EclipseGlyph.RestAngle)*Mathf.Rad2Deg);
                glint.localScale=Vector3.one*(rings[glintTool].rectTransform.rect.width/(2*EclipseGlyph.RingRadius));
            }

            private void AdvanceGlint(int active,float dt,bool snap)
            {
                if (snap)
                {
                    glintTool=active;
                    departing=false;
                    glintAngle=EclipseGlyph.RestAngle;
                    phaseTime=RiseSeconds;
                    return;
                }
                if (!departing && active!=glintTool)
                {
                    departing=true;
                    departureAngle=glintAngle;
                    departureAlpha=highlight.canvasRenderer.GetAlpha();
                    phaseTime=0;
                }
                phaseTime+=dt;
                if (departing)
                {
                    float t=phaseTime/SetSeconds;
                    if (t<1)
                    {
                        glintAngle=Mathf.Lerp(departureAngle,-BelowHorizon,t*t*(2-t));
                        return;
                    }
                    // Resolve the destination only when hidden, including rapid tool changes.
                    departing=false;
                    glintTool=active;
                    phaseTime-=SetSeconds;
                }
                float remaining=1-Mathf.Clamp01(phaseTime/RiseSeconds);
                glintAngle=Mathf.Lerp(EclipseGlyph.RestAngle,Mathf.PI+BelowHorizon,remaining*remaining*(2-remaining));
            }
        }
    }
}
