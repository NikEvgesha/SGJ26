using System.Collections.Generic;
using LittlePlanet.UI;
using TMPro;
using UnityEngine.Events;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace LittlePlanet.PlanetSystem
{
    internal sealed partial class StationScene
    {
        private CrewSuit fitting;
        private Transform mannequin;
        private RectTransform dresser;
        private SuitStyle preview;
        private int rack,zone;
        private float facing;
        private static readonly string[] Tabs={"Шлем","Костюм","Ботинки","Ранец"};

        private static bool AtWardrobe(Vector3 eye) =>
            Mathf.Abs(eye.x-10.15f)<1.64f && eye.z>-.84f && eye.z<1.24f;

        private void DisplaySuit()
        {
            if (mannequin==null)
            {
                mannequin=new GameObject("Fitting").transform;
                mannequin.SetParent(transform,false);
                mannequin.localScale=Vector3.one*StationView.SuitScale;
                mannequin.localPosition=new(10.15f,StationView.EyeHeight+.19f,2);
                fitting=new CrewSuit(mannequin);
            }
            mannequin.localRotation=Quaternion.Euler(0,188,0);
            fitting.Apply(SuitStyle.Current);
            fitting.Pose(0,0,null,0);
        }

        private SuitPortraits photos;
        private readonly List<SuitStyle> history=new();
        private ulong fittingAccount;
        private Sprite rounded;
        private int sheet,overwrite;
        private float suitZoom;
        private bool closeUp,dragging,turned;
        private static readonly string[] Sheets={"Детали","Комплекты","Мои образы","Отряд"};
        private static readonly Color Lagoon=new(.29f,.92f,.82f),Tray=new(.041f,.10f,.149f,1f),
            Card=new(.08f,.165f,.226f),Picked=new(.094f,.259f,.294f);

        private void OpenWardrobe() => StartFitting(false);

        private void StartFitting(bool squad)
        {
            fittingAccount=SuitStyle.ProfileId;
            preview=SuitStyle.Current;
            history.Clear();
            rack=zone=overwrite=0;
            sheet=squad?3:0;
            turned=closeUp=dragging=mixer=false;
            suitZoom=0;
            facing=151;
            footHud.gameObject.SetActive(false);
            deckHeader.gameObject.SetActive(false);
            playerView.Hide();
            crew.Visible(false);
            focused=false;
            Cursor.lockState=CursorLockMode.None;
            Cursor.visible=true;
            photos??=new SuitPortraits(transform);
            RefreshWardrobe();
        }

        private void FrameSuit()
        {
            var cam=view.Camera;
            dresser.localScale=Vector3.one*Mathf.Min(canvas.rect.width/1600,canvas.rect.height/900);
            float half=rack switch {0=>.51f,1=>.81f,2=>.52f,_=>.56f};
            float centre=rack switch {0=>1.707f,1=>1.16f,2=>.46f,_=>1.436f};
            float height=Mathf.Lerp(1.327f,half,suitZoom);
            cam.fieldOfView=2*Mathf.Atan(height/2.95f*Mathf.Max(1,16f/9/cam.aspect))*Mathf.Rad2Deg;
            cam.transform.SetPositionAndRotation(new(10.15f+height*.928f,
                Mathf.Lerp(.998f,centre,suitZoom),-.95f),Quaternion.identity);
            mannequin.localRotation=Quaternion.Euler(0,facing,0);
            fitting.Pose(0,0,null,0);
        }

        private void WardrobeInput(Keyboard keys)
        {
            if (fittingAccount!=SuitStyle.ProfileId) { CloseWardrobe(); return; }
            if (sheet==3 && Time.unscaledTime>=nextRoster && RosterChanged()) RefreshWardrobe();
            if (!steam.OverlayActive && Application.isFocused && (hexField==null || !hexField.isFocused))
            {
                if (keys!=null)
                {
                    if (keys.escapeKey.wasPressedThisFrame || sheet==3 && keys.tabKey.wasPressedThisFrame)
                    { CloseWardrobe(); return; }
                    if (sheet!=3)
                    {
                        if (keys.aKey.isPressed) facing+=Time.unscaledDeltaTime*110;
                        if (keys.dKey.isPressed) facing-=Time.unscaledDeltaTime*110;
                        if (keys.ctrlKey.isPressed && keys.zKey.wasPressedThisFrame) UndoLook();
                    }
                }
                var mouse=Mouse.current;
                if (mouse!=null && sheet!=3 && keys?.ctrlKey.isPressed!=true)
                {
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(dresser,mouse.position.ReadValue(),null,out var p);
                    bool inside=p.x< -48 && Mathf.Abs(p.y)<324;
                    if (mouse.leftButton.wasPressedThisFrame) dragging=inside;
                    if (!mouse.leftButton.isPressed) dragging=false;
                    if (dragging) facing-=mouse.delta.ReadValue().x*.42f;
                    float wheel=mouse.scroll.ReadValue().y;
                    if (inside && wheel!=0 && closeUp!=(wheel>0)) ToggleZoom();
                }
            }
            suitZoom=Mathf.MoveTowards(suitZoom,closeUp?1:0,5*Time.unscaledDeltaTime);
            FrameSuit();
        }

        private void CloseWardrobe()
        {
            DisplaySuit();
            dresser.gameObject.SetActive(false);
            Destroy(dresser.gameObject);
            dresser=null;
            deckHeader.gameObject.SetActive(true);
            footHud.gameObject.SetActive(true);
            crew.Visible(true);
            view.Camera.fieldOfView=Expedition.Fov;
            PlaceDeckCamera();
            photos?.Dispose();
            photos=null;
            roster.Clear();
            history.Clear();
        }

        private void ApplyLook()
        {
            if (fittingAccount!=SuitStyle.ProfileId) { CloseWardrobe(); return; }
            if (hexField!=null && hexField.isFocused) hexField.DeactivateInputField();
            if (!preview.Same(SuitStyle.Current) && !preview.Save(0))
            {
                RefreshWardrobe("Не удалось сохранить образ");
                return;
            }
            crew.Tick(deckEye,yaw,deckCrouch,true);
            CloseWardrobe();
        }

        private void Remember(SuitStyle previous)
        {
            if (history.Count==48) history.RemoveAt(0);
            history.Add(previous);
        }

        private void TryLook(SuitStyle look)
        {
            if (!preview.Same(look)) Remember(preview);
            preview=look;
            zone=overwrite=0;
            mixer=false;
            RefreshWardrobe();
        }

        private void UndoLook()
        {
            if (history.Count==0) return;
            preview=history[^1];
            history.RemoveAt(history.Count-1);
            zone=overwrite=0;
            mixer=false;
            RefreshWardrobe();
        }

        private void ToggleZoom()
        {
            closeUp=!closeUp;
            RefreshWardrobe();
        }

        private void SelectSheet(int index)
        {
            sheet=index;
            mixer=closeUp=turned=false;
            overwrite=0;
            facing=sheet==0 && rack==3 ? 8 : 151;
            RefreshWardrobe();
        }

        private void SelectRack(int part)
        {
            rack=part;
            zone=0;
            mixer=false;
            facing=rack==3 ? 8 : 151;
            RefreshWardrobe();
        }

        // All coordinates in the studio use the same top-left 1600 x 900 frame.
        private RectTransform Place(string name,float x,float y,float w,float h)
            => Box(dresser,name,x-800,450-y,w,h);

        private Image PanelFill(RectTransform rect,Color tint,bool hit=false)
        {
            if (rounded==null)
            {
                const int n=32;
                var tex=new Texture2D(n,n,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp};
                for (int y=0;y<n;y++) for (int x=0;x<n;x++)
                {
                    float dx=Mathf.Max(0,Mathf.Abs(x-15.5f)-5);
                    float dy=Mathf.Max(0,Mathf.Abs(y-15.5f)-5);
                    tex.SetPixel(x,y,new Color(1,1,1,Mathf.Clamp01(11-Mathf.Sqrt(dx*dx+dy*dy))));
                }
                tex.Apply(false,true);
                rounded=Sprite.Create(tex,new Rect(0,0,n,n),Vector2.one*.5f,100,0,
                    SpriteMeshType.FullRect,new Vector4(12,12,12,12));
            }
            var bg=Paint(rect,tint,hit);
            bg.sprite=rounded;
            bg.type=Image.Type.Sliced;
            return bg;
        }

        private TMP_Text Label(string title,float x,float y,float width,int size,Color tint,
            TextAlignmentOptions align=TextAlignmentOptions.Center)
        {
            var text=Caption(dresser,title,x-800,450-y,width,size,tint,align);
            text.overflowMode=TextOverflowModes.Truncate;
            return text;
        }

        private RectTransform Tile(string label,float x,float y,float w,float h,UnityAction click,
            bool selected=false,bool primary=false,Color? custom=null)
        {
            if (selected) PanelFill(Place("Selection",x,y,w+4,h+4),Lagoon);
            var r=Place(label,x,y,w,h);
            var normal=custom ?? (primary ? Gold : selected ? Picked : Card);
            var bg=PanelFill(r,normal,click!=null);
            if (click!=null)
            {
                var button=r.gameObject.AddComponent<EclipseButton>();
                button.targetGraphic=bg;
                button.transition=Selectable.Transition.None;
                button.navigation=new Navigation{mode=Navigation.Mode.None};
                button.Hover=over=>bg.color=over ? Color.Lerp(normal,Color.white,.135f) : normal;
                button.onClick.AddListener(click);
            }
            return r;
        }

        private void TabButton(string title,float x,float y,float w,float h,UnityAction click,
            bool selected=false,bool primary=false,int size=19)
        {
            Tile(title,x,y,w,h,click,selected,primary);
            Label(title,x,y,w-10,size,primary?Ink:selected?Lagoon:click==null ? new Color(.45f,.56f,.62f) : Color.white);
        }

        private void Picture(Texture image,float x,float y,float w,float h)
        {
            var pic=Place("Portrait",x,y,w,h).gameObject.AddComponent<RawImage>();
            pic.raycastTarget=false;
            pic.texture=image;
        }

        private void RefreshWardrobe(string message=null)
        {
            if (dresser!=null)
            {
                dresser.gameObject.SetActive(false);
                Destroy(dresser.gameObject);
            }
            hexField=null;
            fitting.Apply(preview);
            dresser=Box(canvas,"Wardrobe",0,0,1600,900);
            dresser.gameObject.SetActive(false);
            if (sheet==3)
            {
                CrewGallery();
                dresser.gameObject.SetActive(true);
                return;
            }
            PanelFill(Place("Studio",1167,450,816,852),Tray,true);
            Label("ГАРДЕРОБ",950,67,322,32,Color.white,TextAlignmentOptions.Left).fontStyle=FontStyles.Bold;
            Label("Жетоны    "+SuitStyle.Balance,1405,67,274,21,Gold,TextAlignmentOptions.Right);
            DrawSheets();
            switch (sheet)
            {
                case 0: Parts(); break;
                case 1: Lookbook(); break;
                case 2: PersonalLooks(); break;
            }

            PanelFill(Place("Model",382,69,376,70),Tray);
            for (int i=0;i<2;i++)
            {
                bool male=i==1;
                TabButton(male?"Мужской":"Женский",291+i*182,69,170,46,()=>{
                    if (preview.Male==male) return;
                    var look=preview;
                    look.ToggleBody();
                    TryLook(look);
                },preview.Male==male);
            }
            PanelFill(Place("View",382,823,626,86),Tray);
            TabButton("A    <",147,823,116,50,()=>facing+=45);
            TabButton(closeUp?"В полный рост":"Приблизить",302,823,174,50,ToggleZoom);
            TabButton("Развернуть",476,823,154,50,()=>facing+=180);
            TabButton(">    D",619,823,112,50,()=>facing-=45);
            if (!string.IsNullOrEmpty(message))
            {
                PanelFill(Place("Notice",382,744,426,48),Ink);
                Label(message,382,744,408,18,Gold);
            }
            Paint(Place("Line",1167,789,754,1),new Color(.19f,.30f,.36f));
            TabButton("Отмена   Esc",878,830,178,52,CloseWardrobe);
            TabButton("Шаг назад",1061,830,164,52,UndoLook);
            TabButton(preview.Price==0?"Применить":"Купить и надеть     "+preview.Price,
                1350,830,388,52,ApplyLook,false,true,21);
            FrameSuit();
            dresser.gameObject.SetActive(true);
        }

        private void DrawSheets()
        {
            for (int i=0;i<Sheets.Length;i++)
            {
                int index=i;
                float x=882+i*190;
                Tile(Sheets[i],x,132,184,50,()=>SelectSheet(index),custom:Tray);
                Label(Sheets[i],x,129,180,20,sheet==i ? Lagoon : Ice);
                Paint(Place("Active",x,158,190,sheet==i?4:1),sheet==i ? Lagoon : Card);
            }
        }

        private void Parts()
        {
            for (int i=0;i<Tabs.Length;i++)
            {
                int part=i;
                TabButton(Tabs[i],882+i*190,201,178,44,()=>SelectRack(part),rack==i);
            }
            int item=preview.Item(rack);
            int count=SuitStyle.Count(rack);
            float step=count==5 ? 152 : 190;
            for (int i=0;i<count;i++)
            {
                int id=SuitStyle.First(rack)+i;
                float x=1167+(i%(count==5?5:4)-(count==5?2:1.5f))*step;
                float y=count<=5?346:290+(i/4)*112;
                float h=count<=5?206:100;
                Tile(SuitStyle.Names[id],x,y,step-12,h,()=>{
                    var look=preview;
                    look.Choose(rack,id);
                    TryLook(look);
                },id==item);
                if (id!=21)
                {
                    var sample=default(SuitStyle);
                    if (preview.Male && (rack==1 || rack==2)) sample.ToggleBody();
                    sample.Choose(rack,id);
                    float size=rack switch {0=>74,1=>148,2=>128,_=>98};
                    Picture(photos.Photo(id,sample,rack),x,y-13,size*1.3f,size);
                    Label(SuitStyle.Names[id],x,y+h*.5f-18,164,17,item==id?Lagoon:Color.white);
                }
                else Label(SuitStyle.Names[id],x,y,170,18,id==item?Lagoon:Color.white);
                if ((SuitStyle.Owned&(1<<id))==0)
                    Label(SuitStyle.Cost[id].ToString(),x+step*.5f-32,y-h*.5f+16,46,15,Gold);
            }
            if (SuitStyle.Zones[item].Length!=0) PaintControls();
            else Label("Ранец снят",1167,575,700,22,Ice);
        }
    }
}
