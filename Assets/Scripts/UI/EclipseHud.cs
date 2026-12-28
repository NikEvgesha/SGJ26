using System.Collections.Generic;
using LittlePlanet.PlanetSystem;
using LittlePlanet.RuntimeInput;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using Shape = LittlePlanet.UI.EclipseGlyph.Shape;

namespace LittlePlanet.UI
{
    // Project scanner markers after SurfaceSession has positioned the camera.
    [DefaultExecutionOrder(120)]
    internal sealed partial class EclipseHud : MonoBehaviour
    {
        private static readonly Vector2 TopLeft = new(0,1), TopRight = new(1,1), Middle = new(.5f,.5f), Bottom = new(.5f,0);
        private static readonly Color Ink = new(.022f,.034f,.046f,.965f);
        private static readonly Color Silver = new(.94f,.97f,1f);
        private static readonly Color Muted = new(.57f,.65f,.7f);
        private static readonly Color Halo = new(.78f,.89f,1f);
        private static readonly string[] Names = { "Плавление", "Мох", "Трава" };
        private static readonly Shape[] Symbols = { Shape.Heat, Shape.Moss, Shape.Grass };
        private static readonly string[] Help = { "Зажми ЛКМ на экваторе", "Растёт у открытой воды", "Растёт на зрелом мху" };

        private Planet planet;
        private SoundManager sound;
        private UpgradePanel upgrades;
        private TMP_FontAsset font;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal TMP_FontAsset DeveloperFont => font;
#endif
        private RectTransform root, menu;
        private HorizonTabs tabs;
        private TMP_Text amount, tooltip, hint;
        private readonly List<Row> rows = new();
        private float hintUntil;
        private string brushHint, notice;
        private GameObject shop, settings;
        private bool settingsOpen;
        private Material sky;
        private Skybox skybox;
        private Material previousSky;

        private sealed class Row
        {
            public UpgradeDefinition upgrade;
            public TMP_Text level, price;
            public Button button;
            public Image[] segments;
        }

        public static void Create(Planet owner, UpgradePanel panel, Font face)
        {
            var obj = new GameObject("Eclipse",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
            obj.layer = 5;
            var canvas = obj.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 12;
            var scaler = obj.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new(1920,1080);
            scaler.matchWidthOrHeight = 1;
            var hud = obj.AddComponent<EclipseHud>();
            hud.planet = owner;
            hud.upgrades = panel;
            hud.root = (RectTransform)obj.transform;
            if (face != null) hud.font = TMP_FontAsset.CreateFontAsset(face);
        }

        private void Start()
        {
            sound = FindFirstObjectByType<SoundManager>();
            if (sound != null) sound.ExternalSettings = true;
            var cam = Camera.main;
            if (cam != null)
            {
                if (!cam.TryGetComponent(out skybox)) skybox = cam.gameObject.AddComponent<Skybox>();
                previousSky = skybox.material;
                sky = new Material(Resources.Load<Shader>("EclipseSky"));
                if (planet.OnSurface) sky.SetFloat("_Surface",1);
                skybox.material = sky;
            }

            // Darken the edges just enough for the controls to hold up over bright ice.
            Fade(true);
            Fade(false);
            if (!planet.OnSurface)
            {
                var bar=Rect(root,"Horizon",Bottom,0,156,1920,1);
                tabs=new HorizonTabs(bar,font,Names,Symbols,i=>planet.SelectTool((SurfaceTool)i));
            }
            hint = Label(root,Bottom,0,43,920,22,"",TextAlignmentOptions.Center,2);
            hint.color = Silver;
            MakeMenu();

            var counter = Rect(root,"Science",TopLeft,105,-75,80,80);
            Glyph(counter,Shape.Science,0,0,70,70,Color.white);
            amount=Label(counter,Middle,192,0,280,29,"",TextAlignmentOptions.Left,4);
            planet.Currency.AmountChanged += OnCurrency;
            planet.BrushHintChanged += OnHint;
            planet.IceModeChanged += OnMode;
            upgrades.WindowStateChanged += OnShop;
            upgrades.UpgradePurchased += Purchased;
            OnCurrency(planet.Currency.Amount);
            if (planet.OnSurface)
            {
                MakeSurfaceHud();
                return;
            }
            Icon("Construction",Shape.Observatory,-275,"Строительство    B",Construction);
            Icon("Upgrades",Shape.Rise,-172,"Улучшения    U",upgrades.Toggle);
            Icon("Options",Shape.Cog,-72,"Настройки    Tab",ToggleSettings);
            tooltip = Label(root,TopRight,-270,-143,440,22,"",TextAlignmentOptions.Right,2);
            tooltip.color = Silver;
            tabs.Layout((int)planet.Tool,root.rect.width,0,true);
        }

        private static RectTransform Rect(Transform parent,string title,Vector2 anchor,float x,float y,float w,float h)
        {
            var r = (RectTransform)new GameObject(title,typeof(RectTransform)).transform;
            r.gameObject.layer = 5;
            r.SetParent(parent,false);
            r.anchorMin = r.anchorMax = anchor;
            r.anchoredPosition = new(x,y);
            r.sizeDelta = new(w,h);
            return r;
        }

        private static T Draw<T>(RectTransform r,Color color,bool hit=false) where T: Graphic
        {
            var g=r.gameObject.AddComponent<T>();
            g.color=color;
            g.raycastTarget=hit;
            return g;
        }

        private static EclipseGlyph Glyph(Transform parent, Shape kind,float x,float y,float w,float h,Color color)
        {
            var icon=Draw<EclipseGlyph>(Rect(parent,kind.ToString(),Middle,x,y,w,h),color);
            icon.shape=kind;
            return icon;
        }

        // Anchor to the left edge of the actual number, including right-aligned
        // amounts and multi-line settlement rows, once TMP has laid them out.
        internal static void ScienceIcon(TMP_Text label,int line=0)
        {
            var icon=Glyph(label.transform,Shape.Science,0,0,72,72,label.color);
            icon.rectTransform.localScale=Vector3.one*(label.fontSize/44f);
            label.OnPreRenderText+=info=>{
                if (line>=info.lineCount || info.characterCount==0) return;
                var row=info.lineInfo[line];
                icon.rectTransform.anchoredPosition=new Vector2(row.lineExtents.min.x-label.fontSize,
                    (row.ascender+row.descender)*.5f);
            };
        }

        private TMP_Text Label(Transform parent,Vector2 anchor,float x,float y,float w,float size,string text,
            TextAlignmentOptions align=TextAlignmentOptions.Center,float tracking=0)
        {
            var label=Draw<TextMeshProUGUI>(Rect(parent,"Label",anchor,x,y,w,size*1.6f),Color.white);
            if (font != null) label.font=font;
            label.fontSize=size;
            label.alignment=align;
            label.characterSpacing=tracking;
            label.textWrappingMode=TextWrappingModes.NoWrap;
            label.text=text;
            return label;
        }

        private static EclipseButton ButtonAt(RectTransform r,UnityAction click)
        {
            var hit=Draw<Image>(r,Color.clear,true);
            var button=r.gameObject.AddComponent<EclipseButton>();
            button.targetGraphic=hit;
            button.transition=Selectable.Transition.None;
            button.navigation=new Navigation { mode=Navigation.Mode.None };
            if (click!=null) button.onClick.AddListener(click);
            return button;
        }

        private void Fade(bool top)
        {
            var strip=Glyph(root,Shape.Fade,0,0,0,top ? 242 : 355,new Color(.006f,.012f,.02f,0.98f)).rectTransform;
            strip.anchorMin=new(0,top ? 1 : 0);
            strip.anchorMax=new(1,top ? 1 : 0);
            strip.anchoredPosition=new(0,(top ? -1 : 1)*strip.sizeDelta.y/2);
            if (top) strip.localScale = new Vector3(1,-1,1);
        }

        private void Icon(string title, Shape shape,float x,string help,UnityAction click)
        {
            var r=Rect(root,title,TopRight,x,-71,86,86);
            var btn=ButtonAt(r,click);
            var glow=Glyph(r,Shape.Glow,0,-29,36,36,Halo);
            glow.rectTransform.localScale=Vector3.one*.36f;
            glow.enabled=false;
            var icon=Glyph(r,shape,0,0,52,52,Silver);
            btn.Hover=over=>
            {
                if (tooltip==null || icon==null) return;
                glow.enabled=over;
                icon.color=over ? Color.white : Silver;
                tooltip.text=over ? help : "";
            };
        }

        private void Update()
        {
            if (planet.OnSurface)
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (DeveloperPanel.Blocked) return;
#endif
                SurfaceKeys();
                return;
            }
            if (InputCompat.WasKeyPressedThisFrame(KeyCode.B)) Construction();
            if (InputCompat.WasKeyPressedThisFrame(KeyCode.Tab)) ToggleSettings();
            if (InputCompat.WasKeyPressedThisFrame(KeyCode.Escape)) Close();
        }

        private void LateUpdate()
        {
            if (planet.OnSurface)
            {
                UpdateSurfaceSky();
                UpdateSurfaceHud();
            }
            else tabs.Layout((int)planet.Tool,root.rect.width,Time.unscaledDeltaTime);
            int hover=tabs?.Hover ?? -1;
            hint.text=planet.MenuOpen ? "" : hover>=0 ? Help[hover] : Time.unscaledTime<hintUntil ? notice : brushHint ?? "";
        }

        // Use the active surface camera's own material. The station window and
        // menu also use EclipseSky but have their own cameras and star fields.
        internal void UpdateSurfaceSky()
        {
            if (sky==null || skybox==null || !planet.OnSurface) return;
            var radial=(skybox.transform.position-planet.transform.position).normalized;
            var local=planet.transform.InverseTransformDirection(radial);
            sky.SetVector("_Horizon",radial);
            sky.SetVector("_Climate",new Vector4(local.x,local.y,local.z,Mathf.Clamp01(planet.Atmosphere*.01f)));
        }

        private void OnCurrency(int value)
        {
            amount.text=value.ToString();
            if (upgrades.IsWindowOpen) RefreshShop();
        }

        private void OnHint(string text) => brushHint=text;
        private void OnMode(bool continuous) => Notice(continuous ? "Сплошной лёд" : "Лёд по тайлам");

        private void Notice(string text)
        {
            notice=text;
            hintUntil=Time.unscaledTime+2.5f;
        }

        private void Construction()
        {
            Close();
            Notice("Строительство пока недоступно");
        }

        private void MakeMenu()
        {
            menu=Rect(root,"Windows",Middle,0,0,0,0);
            menu.anchorMin=Vector2.zero;
            menu.anchorMax=Vector2.one;
            var dismiss=ButtonAt(menu,Close);
            dismiss.targetGraphic.color=new Color(.01f,.018f,.03f,.42f);
            shop=Panel("Улучшения",420);
            settings=Panel("Настройки",620);
            for (int i=0; i<upgrades.IceUpgrades.Count; i++)
            {
                var definition=upgrades.IceUpgrades[i];
                var r=Rect(shop.transform,definition.name,Middle,0,27-139*i,498,116);
                var row=new Row {upgrade=definition,segments=new Image[definition.MaxLevel]};
                rows.Add(row);
                Glyph(r,definition.UpgradeType==UpgradeType.MeltPower ? Shape.Heat : Shape.Star,-211,8,64,64,Silver);
                Label(r,Middle,-20,33,275,24,definition.UpgradeName,TextAlignmentOptions.Left);
                row.level=Label(r,Middle,-20,-3,275,19,"",TextAlignmentOptions.Left);
                row.level.color=Silver;
                for (int j=0; j<definition.MaxLevel; j++)
                {
                    float step=247f/definition.MaxLevel;
                    row.segments[j]=Draw<Image>(Rect(r,"Level",Middle,-157+(j+.5f)*step,-37,step-5,3),Muted);
                }
                var buy=Rect(r,"Buy",Middle,181,0,124,80);
                row.button=ButtonAt(buy,()=>upgrades.Buy(definition));
                row.button.targetGraphic.color=new Color(.52f,.68f,.78f,.15f);
                var star=Glyph(buy,Shape.Science,-32,0,70,70,Silver);
                star.rectTransform.localScale=Vector3.one*.58f;
                row.price=Label(buy,Middle,19,0,74,23,"");
                var colors=row.button.colors;
                colors.highlightedColor=new Color(.8f,1,1,1);
                colors.normalColor=new Color(.6f,.68f,.72f,.7f);
                colors.disabledColor=new Color(.5f,.5f,.5f,.5f);
                row.button.colors=colors;
                row.button.transition=Selectable.Transition.ColorTint;
            }
            var monitor=Label(settings.transform,Middle,0,166,344,18,"");
            MonitorChoice.Show(monitor);
            ActionButton(settings.transform,"<",-201,166,54,()=>MonitorChoice.Cycle(monitor,-1));
            ActionButton(settings.transform,">",201,166,54,()=>MonitorChoice.Cycle(monitor,1));
            if (sound!=null)
            {
                Volume("Музыка",77,sound.MusicVolume,sound.SetMusicVolume);
                Volume("Звуки",6,sound.SoundVolume,sound.SetSoundVolume);
            }
            if (planet.OnSurface)
            {
                Label(settings.transform,Middle,0,-69,500,18,"WASD   движение       Мышь   обзор");
                Label(settings.transform,Middle,0,-108,500,18,"Shift   бег       Ctrl   присесть       C   камера");
                Label(settings.transform,Middle,0,-228,500,17,"Esc   кооператив       Tab   настройки");
                Label(settings.transform,Middle,0,-148,500,18,"Пробел   прыжок      1–4   инструменты");
                Label(settings.transform,Middle,0,-188,500,18,"ЛКМ   действие       ПКМ   режим «Дуэта»");
                menu.gameObject.SetActive(false);
                return;
            }
            Label(settings.transform,Middle,0,-69,500,18,"ЛКМ   действие       ПКМ   вращение");
            Label(settings.transform,Middle,0,-108,500,18,"Колесо   масштаб       I   сменить лёд");
            Label(settings.transform,Middle,0,-148,500,18,"B   строительство       U   улучшения");
            Label(settings.transform,Middle,0,-188,500,18,"1   плавление       2   мох       3   трава");
            menu.gameObject.SetActive(false);
        }

        private GameObject Panel(string title,float height)
        {
            var panel=Rect(menu,title,Middle,0,0,570,height);
            ButtonAt(panel,null).targetGraphic.color=Ink;
            float top=height/2;
            Glyph(panel,Shape.Horizon,0,top,570,8,Silver);
            Glyph(panel,Shape.Horizon,0,-top,570,8,Silver);
            Label(panel,Middle,0,top-59,410,31,title,TextAlignmentOptions.Center,4);
            var exit=Rect(panel,"Close",Middle,235,top-56,60,60);
            ButtonAt(exit,Close);
            Glyph(exit,Shape.Close,0,0,32,32,Silver);
            return panel.gameObject;
        }

        private void Volume(string title, float y, float initial, UnityAction<float> apply)
        {
            Label(settings.transform,Middle,-142,y,170,22,title,TextAlignmentOptions.Left);
            var track=Rect(settings.transform,title,Middle,90,y,260,48);
            var slider=track.gameObject.AddComponent<Slider>();
            Draw<Image>(track,Color.clear,true);
            Draw<Image>(Rect(track,"Track",Middle,0,0,260,2),Muted);
            var thumb=Glyph(track,Shape.Dot,0,0,24,24,Color.white);
            slider.transition=Selectable.Transition.None;
            slider.handleRect=thumb.rectTransform;
            slider.targetGraphic=thumb;
            slider.value=initial;
            slider.onValueChanged.AddListener(apply);
        }

        private void Purchased(UpgradeDefinition def,int level) => RefreshShop();

        private void RefreshShop()
        {
            foreach(var row in rows)
            {
                var def=row.upgrade;
                var type=def.UpgradeType;
                int level=upgrades.GetUpgradeLevel(type);
                bool max=level>=def.MaxLevel;
                int cost=upgrades.GetPriceForLevel(def,level);
                float value=type==UpgradeType.MeltPower ? planet.MeltPower : planet.MeltRadius;
                string state=UpgradePanel.FormatValue(value,type);
                if (!max) state+="   >   "+UpgradePanel.FormatValue(value+def.ValuePerLevel,type);
                row.level.text=$"{level}/{def.MaxLevel}      {state}";
                row.button.interactable=!max && planet.Currency.Amount>=cost;
                row.price.text=max ? "Макс" : cost.ToString();
                row.price.color=row.button.interactable ? Color.white : Muted;
                for (int i=0; i<row.segments.Length; i++)
                    row.segments[i].color=i<level ? Color.white : new Color(.25f,.31f,.37f);
            }
        }

        private void OnShop(bool open)
        {
            if (open)
            {
                settingsOpen=false;
                RefreshShop();
            }
            ShowMenu();
        }

        private void ToggleSettings()
        {
            lobbyOpen=false;
            if (upgrades.IsWindowOpen) upgrades.SetWindowOpen(false);
            settingsOpen=!settingsOpen;
            ShowMenu();
        }

        private void Close()
        {
            lobbyOpen=false;
            settingsOpen=false;
            if (upgrades.IsWindowOpen) upgrades.SetWindowOpen(false);
            else ShowMenu();
        }

        private void ShowMenu()
        {
            hintUntil=0;
            planet.MenuOpen=lobbyOpen || settingsOpen || upgrades.IsWindowOpen;
            if (lobbyPanel!=null)
            {
                lobbyPanel.SetActive(lobbyOpen);
                nextRefresh=0;
            }
            settings.SetActive(settingsOpen);
            shop.SetActive(upgrades.IsWindowOpen);
            menu.gameObject.SetActive(planet.MenuOpen);
        }

        private void OnDestroy()
        {
            toolStudio?.Dispose();
            if (flightSky!=null) Destroy(flightSky);
            if (planet!=null)
            {
                planet.MenuOpen=false;
                planet.Currency.AmountChanged-=OnCurrency;
                planet.BrushHintChanged-=OnHint;
                planet.IceModeChanged-=OnMode;
            }
            if (sound!=null) sound.ExternalSettings=false;
            if (upgrades!=null)
            {
                upgrades.WindowStateChanged-=OnShop;
                upgrades.UpgradePurchased-=Purchased;
            }
            if (skybox!=null) skybox.material=previousSky;
            if (sky!=null) Destroy(sky);
            if (font!=null)
            {
                Destroy(font.material);
                foreach(var atlas in font.atlasTextures) Destroy(atlas);
                Destroy(font);
            }
        }
    }
}
