using LittlePlanet.RuntimeInput;
using LittlePlanet.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using TMPro;

namespace LittlePlanet.PlanetSystem
{
    internal sealed partial class StationScene : MonoBehaviour
    {
        [SerializeField] private bool mainMenu;
        [SerializeField,Range(1,3600)] private int shiftSeconds=30;
        [SerializeField] private Font font;
        private TMP_FontAsset face;
        private Expedition run;
        private PlanetSteamSession steam;
        private ExpeditionLink link;
        private StationView view;
        private StationCrew crew;
        private PlayerView playerView;
        private Vector3 deckEye;
        private RectTransform canvas, page, beacon, deckHeader;
        private TMP_Text notice, marker, stationCount, deckKeys;
        private const float WalkSpeed=3.65f;
        private float pitch=-10,yaw;
        private float deckCrouch, jumpHeight, jumpSpeed;
        private int lastCount;
        private CrewMarkers crewMarkers;
        private bool focused;
        private static readonly Color Ice=new(.67f,.85f,.96f);
        private static readonly Color Gold=new(1,.79f,.50f);
        private static readonly Color Ink=new(.027f,.062f,.102f,.96f);

        private void Awake()
        {
            run=Expedition.Open(shiftSeconds);
            steam=run.Steam;
            link=run.Link;
        }

        private void Start()
        {
            UiInputRuntime.EnsureEventSystem();
            face=TMP_FontAsset.CreateFontAsset(font);
            view=new StationView(transform,mainMenu);
            var ui=new GameObject("Orbit",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
            canvas=(RectTransform)ui.transform;
            if (!mainMenu) canvas.SetParent(transform,false);
            ui.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
            var scaler=ui.GetComponent<CanvasScaler>();
            scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution=new Vector2(1600,900);
            scaler.matchWidthOrHeight=.5f;
            Cursor.lockState=CursorLockMode.None;
            Cursor.visible=true;
            if (mainMenu)
            {
                MonitorChoice.Restore();
                Home();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                Debug.Log($"[LittlePlanet] Main menu ready. Scene={gameObject.scene.name} index={gameObject.scene.buildIndex}");
#endif
            }
            else
            {
                playerView=new PlayerView(transform,view.Camera,true);
                DeckHud();
                SetupClub();
                EnterHub();
            }
        }

        private void OnEnable()
        {
            if (!mainMenu && view!=null) EnterHub();
        }

        private void OnDisable()
        {
            if (terminalActive)
            {
                CloseTerminal();
                terminalActive=closingTerminal=false;
            }
            if (observation!=null) CloseObservation();
            if (dresser!=null) CloseWardrobe();
            seatedSuit?.Dispose();
            seatedSuit=null;
            club?.Dispose();
            club=null;
            crew?.Dispose();
            crew=null;
        }

        private void EnterHub()
        {
            canvas.gameObject.SetActive(true);
            crew=new StationCrew(link,transform);
            club=new StationClub(link,crew);
            crew.Club=club;
            crew.Pieces=pieces;
            DisplaySuit();
            active=null;
            choosing=watching=showingResult=false;
            matchUi.gameObject.SetActive(false);
            deckHeader.gameObject.SetActive(true);
            bool returning=link.Shift>0;
            deckEye=StationView.Spawn(steam.SpawnSlot,returning);
            pitch=returning ? -3 : -5;
            deckCrouch=jumpHeight=jumpSpeed=0;
            view.UpdateDoors(club,1);
            focused=false;
            lastCount=lastSeats=lastTotal=-1;
            ClearPage();
            boarding.gameObject.SetActive(false);
            footHud.gameObject.SetActive(true);
            view.Camera.fieldOfView=Expedition.Fov;
            ShowProgress(link.Progress);
            UpdateRoomLabels();
            yaw=StationView.ArrivalYaw(steam.SpawnSlot,returning,suggestion!=null);
            PlaceDeckCamera();
            AnnounceWater();
            run.Arrive(Stage.Hub);
        }

        private static RectTransform Box(Transform parent,string name,float x,float y,float width,float height,
            Vector2? anchor=null)
        {
            var r=(RectTransform)new GameObject(name,typeof(RectTransform)).transform;
            r.SetParent(parent,false);
            r.anchorMin=r.anchorMax=anchor ?? new Vector2(.5f,.5f);
            r.anchoredPosition=new Vector2(x,y);
            r.sizeDelta=new Vector2(width,height);
            return r;
        }

        private static Image Paint(RectTransform r,Color color,bool hit=false)
        {
            var image=r.gameObject.AddComponent<Image>();
            image.color=color;
            image.raycastTarget=hit;
            return image;
        }

        private TMP_Text Caption(Transform parent,string content,float x,float y,float width,int size,
            Color? tint=null,TextAlignmentOptions align=TextAlignmentOptions.Center,Vector2? anchor=null)
        {
            var text=Box(parent,"Caption",x,y,width,size*1.72f,anchor).gameObject.AddComponent<TextMeshProUGUI>();
            text.font=face;
            text.fontSize=size;
            text.text=content;
            text.alignment=align;
            text.color=tint ?? Color.white;
            text.raycastTarget=false;
            text.richText=false;
            text.textWrappingMode=TextWrappingModes.NoWrap;
            text.overflowMode=TextOverflowModes.Ellipsis;
            return text;
        }

        private static void Symbol(Transform parent,EclipseGlyph.Shape kind,float x,float y,float w,float h,Color color)
        {
            var glyph=Box(parent,kind.ToString(),x,y,w,h).gameObject.AddComponent<EclipseGlyph>();
            glyph.shape=kind;
            glyph.color=color;
            glyph.raycastTarget=false;
        }

        private TMP_Text Choice(string label,float x,float y,float width,UnityEngine.Events.UnityAction click,
            bool primary=false,Transform parent=null)
        {
            var r=Box(parent ?? page,label,x,y,width,54);
            var button=r.gameObject.AddComponent<EclipseButton>();
            var normal=primary ? Gold : new Color(.30f,.50f,.68f,.24f);
            var bg=Paint(r,normal,true);
            button.targetGraphic=bg;
            button.transition=Selectable.Transition.None;
            button.navigation=new Navigation {mode=Navigation.Mode.None};
            button.Hover=over=>{
                if (button.interactable)
                    bg.color=over ? (primary ? new Color(1,.89f,.7f) : new Color(.38f,.65f,.91f,.42f)) : normal;
            };
            button.onClick.AddListener(click);
            return Caption(r,label,0,0,width-16,19,primary ? Ink : Color.white);
        }

        private void ClearPage()
        {
            if (page!=null)
            {
                page.gameObject.SetActive(false);
                Destroy(page.gameObject);
            }
            page=null;
            notice=null;
            steam.SetPublicDiscovery(false);
        }

        private void Panel(string title,float width,float height)
        {
            ClearPage();
            if (mainMenu) SetMenuDepth(false);
            page=Box(canvas,title,0,0,width,height);
            Paint(page,Ink,true);
            Symbol(page,EclipseGlyph.Shape.Horizon,0,height*.5f-87,width-50,6,Ice);
            Caption(page,title,0,height*.5f-47,width-24,28);
            notice=Caption(page,"",0,-height*.5f+109,width-34,16,Gold);
        }

        private void DeckHud()
        {
            var top=new Vector2(0,1);
            deckHeader=Box(canvas,"Station",0,0,0,0);
            deckHeader.anchorMin=Vector2.zero;
            deckHeader.anchorMax=Vector2.one;
            var shade=new Color(.016f,.046f,.08f,.88f);
            var status=Box(deckHeader,"Shift",225,-63,394,78,top);
            Paint(status,shade);
            Paint(Box(status,"Signal",-195,0,4,78),Gold);
            deckHint=Caption(status,"",2,15,360,20,Gold,TextAlignmentOptions.Left);
            stationCount=Caption(status,"",2,-15,360,16,Ice,TextAlignmentOptions.Left);
            var pause=Box(deckHeader,"Crew menu",-224,-46,392,44,Vector2.one);
            Paint(pause,shade);
            deckKeys=Caption(pause,"",0,0,380,17);
            footHud=Box(canvas,"On foot",0,0,0,0);
            footHud.anchorMin=Vector2.zero;
            footHud.anchorMax=Vector2.one;
            Symbol(footHud,EclipseGlyph.Shape.Dot,0,0,32,32,Color.white);
            crewMarkers=new CrewMarkers(footHud,face,steam);
            beacon=Box(footHud,"Beacon",0,0,365,43);
            Paint(beacon,new Color(.018f,.05f,.09f,.89f));
            marker=Caption(beacon,"",0,0,361,17,Gold);
            var controls=Box(footHud,"Controls",242,60,428,72,Vector2.zero);
            Paint(controls,shade);
            Caption(controls,"WASD  движение    Мышь  обзор    C  камера",0,13,396,16,Color.white,TextAlignmentOptions.Left);
            Caption(controls,"Shift  бег    Ctrl  присесть    Пробел  прыжок",0,-13,396,16,Ice,TextAlignmentOptions.Left);
            BoardingPanel();
            TerminalSign();
        }

        private void AnnounceWater()
        {
            if (link.Progress.HasWater && !run.WaterAnnounced)
            {
                run.WaterAnnounced=true;
                if (link.Lab.HasScanner) return;
                var banner=Box(footHud,"Water discovery",0,-116,526,85,new Vector2(.5f,1));
                Paint(banner,Ink);
                Symbol(banner,EclipseGlyph.Shape.Drop,-214,0,60,60,new Color(.35f,.92f,1));
                Symbol(banner,EclipseGlyph.Shape.Horizon,0,-42,526,6,Ice);
                Caption(banner,"На планете появилась вода",43,15,438,23,Color.white,TextAlignmentOptions.Left);
                waterHint=Caption(banner,"Сканер доступен в улучшениях экипажа",43,-15,438,17,Ice,TextAlignmentOptions.Left);
                Destroy(banner.gameObject,10);
            }
        }

        private void Pause()
        {
            Panel("Экипаж",570,620);
            void Seat(string name,int seat) =>
                Caption(page,name,seat%2==0 ? -120 : 120,176-38*(seat/2),222,17,seat==0 ? Gold : Ice);
            Seat((steam.GetPersonaName(steam.LocalPeerId) ?? "Игрок")+"    ·    ты",0);
            int i=1;
            foreach (var id in crew.Players) Seat(steam.GetPersonaName(id) ?? "Игрок",i++);
            if (steam.HasLobby)
            {
                if (steam.IsHost)
                    Choice("Пригласить",-120,-7,224,()=>{
                        if (steam.OverlayAvailable) steam.Invite();
                        else notice.text="Оверлей недоступен. Скопируй код лобби.";
                    });
                Choice("Скопировать код",steam.IsHost ? 120 : 0,-7,224,()=>{
                    GUIUtility.systemCopyBuffer=steam.LobbyId.ToString();
                    notice.text="Код лобби скопирован";
                });
            }
            else Caption(page,"Одиночная игра",0,-2,460,17,Ice);
            Choice("Продолжить",0,-90,464,ClearPage,true);
            bool canSave=link.Leader && !WorldSave.Preview;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            canSave &= !link.Lab.Tuning.Active;
#endif
            Choice("Настройки",canSave ? -120 : 0,-154,canSave ? 224 : 464,Options);
            if (canSave)
                Choice("Сохранить мир",120,-154,224,()=>{
                    run.SaveWorld();
                    notice.text=run.SaveMessage;
                });
            Choice("Завести баг",-120,-236,224,()=>BugReportWindow.Show(canvas,face));
            Choice("В главное меню",120,-236,224,run.Leave);
            notice.text=link.Leader ? run.SaveMessage ?? "Автосохранение после смены и покупок" : "Мир сохраняется у хоста";
        }

        private void ShowCrewStatus()
        {
            string shift=$"Смена   {link.Shift+1:00}   ·   {link.Duration} с";
            deckKeys.text=link.Aboard ? "E   Выйти       Esc   Экипаж" : "G   Гардероб    Tab   Отряд    Esc   Экипаж";
            stationCount.text=link.Aboard ? shift : $"Экипаж   {lastCount} / {steam.MaxPlayers}       {shift}";
        }

        private void PlaceDeckCamera()
        {
            var look=Quaternion.Euler(pitch,yaw,0)*Vector3.forward;
            var pose=new SurfacePose {up=Vector3.up,look=look,crouch=deckCrouch};
            playerView.Place(run.ThirdPerson,deckEye,pose,transform.TransformPoint(deckEye+look*5));
        }

        private int NearbyActivity()
        {
            int i=StationClub.Near(deckEye);
            if (i==StationClub.MuseumDoor && club.MuseumOpen || i==StationClub.GardenDoor && club.GardenOpen) return -1;
            return i;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal bool CanOpenDeveloperPanel => !mainMenu && !terminalActive && !link.Aboard && page==null &&
            dresser==null && active==null && observation==null && crew!=null;
        internal TMP_FontAsset DeveloperFont => face;
        internal StationClub DeveloperClub => club;
#endif

        private void Walk()
        {
            if (link.Target!=Stage.Hub) return;
            if (run.InFlight)
            {
                crew.Tick(deckEye,yaw,deckCrouch);
                return;
            }
            // Keep doors and the host's snapshots live while F8 owns the input.
            club.Tick(Time.unscaledDeltaTime);
            view.UpdateDoors(club,Time.unscaledDeltaTime);
            if (museumShown!=club.MuseumOpen || gardenShown!=club.GardenOpen) UpdateRoomLabels();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (DeveloperPanel.Blocked)
            {
                focused=false;
                crew.Tick(deckEye,yaw,deckCrouch);
                return;
            }
#endif
            var keys=Keyboard.current;
            var game=club.Active(club.Me);
            pieces.Draw(club,selected,game!=null && game.Game==Table.Checkers && game.Turn==game.Seat(club.Me),Time.unscaledDeltaTime);
            view.DoorOpen=pieces.CanPass;
            if (!view.DoorOpen && Mathf.Abs(deckEye.x+6.87f)<.57f && Mathf.Abs(deckEye.z-11.85f)<.25f)
                deckEye.z=deckEye.z<11.85f?11.58f:12.12f;
            if (dresser!=null)
            {
                WardrobeInput(keys);
                crew.Tick(deckEye,yaw,deckCrouch);
                return;
            }
            if (AtTable(keys,game))
            {
                crew.Tick(deckEye,yaw,deckCrouch);
                return;
            }
            if (Rest(keys))
            {
                crew.Tick(deckEye,yaw,deckCrouch);
                return;
            }
            if (observation!=null)
            {
                Observe(keys);
                crew.Tick(deckEye,yaw,deckCrouch);
                return;
            }
            if (BugReportWindow.Current!=null)
            {
                if (keys!=null && keys.escapeKey.wasPressedThisFrame && !steam.OverlayActive) BugReportWindow.Current.Close();
                crew.Tick(deckEye,yaw,deckCrouch);
                return;
            }
            if (terminalActive)
            {
                TerminalUpdate(keys);
                crew.Tick(deckEye,yaw,deckCrouch);
                return;
            }
            if (keys!=null && keys.escapeKey.wasPressedThisFrame && !steam.OverlayActive)
            {
                if (page==null) Pause();
                else ClearPage();
            }
            bool playing=page==null && Application.isFocused && !steam.OverlayActive;
            if (playing && !link.Aboard && keys!=null && (keys.gKey.wasPressedThisFrame || keys.tabKey.wasPressedThisFrame))
            {
                StartFitting(keys.tabKey.wasPressedThisFrame);
                return;
            }
            if (playing && keys!=null && keys.eKey.wasPressedThisFrame)
            {
                int seat=SeatHint();
                if (seat>=0)
                {
                    if (!link.Leader) crew.Tick(deckEye,yaw,deckCrouch,true);
                    if (club.Free(seat)) club.Request(1,ClubAction.Sit,new Vector2(seat,0));
                    return;
                }
                int index=NearbyActivity();
                if (!link.Aboard && index>=0)
                {
                    // Send the guest's arrival before asking the host for a seat.
                    if (!link.Leader) crew.Tick(deckEye,yaw,deckCrouch,true);
                    if (index>=3) club.Request(index,ClubAction.Door);
                    else OpenTable(index);
                    return;
                }
                if (!link.Aboard && AtWardrobe(deckEye))
                {
                    OpenWardrobe();
                    return;
                }
                if (!link.Aboard && StationView.AtTerminal(deckEye))
                {
                    OpenTerminal();
                    return;
                }
                if (!link.Aboard && ExhibitAt(deckEye)!=Exhibit.None)
                {
                    OpenObservation();
                    return;
                }
                ToggleBoarding();
            }
            bool walking=playing && !link.Aboard;
            if (!Application.isBatchMode)
            {
                Cursor.lockState=walking ? CursorLockMode.Locked : CursorLockMode.None;
                Cursor.visible=!walking;
            }
            if (walking && focused && Mouse.current!=null)
            {
                Vector2 delta=Mouse.current.delta.ReadValue()*(.105f*Expedition.Sensitivity);
                yaw=(yaw+delta.x)%360;
                pitch=Mathf.Clamp(pitch-delta.y,-85,85);
            }
            focused=walking;
            if (!link.Aboard)
            {
                var input=walking && keys!=null ? new FpsInput(keys) : default;
                if (input.ToggleView) run.ThirdPerson=!run.ThirdPerson;
                float dt=Mathf.Min(Time.deltaTime,.06f);
                deckCrouch=FpsInput.Stance(deckCrouch,input.Crouch,dt);
                var move=new Vector3(input.Move.x,0,input.Move.y);
                var step=Quaternion.Euler(0,yaw,0)*move*(WalkSpeed*FpsInput.Speed(input.Sprint,deckCrouch,link.Lab.SprintFactor)*dt);
                var p=deckEye;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                step*=link.Lab.Tuning.Factor(DeveloperBalance.Speed);
#endif
                MoveOnDeck(ref p,step,input.Jump,dt);
                p.y=StationView.Ground(p)+StationView.EyeHeight+jumpHeight-StationView.SuitScale*PlanetIce.CrouchDrop*deckCrouch;
                deckEye=p;
                PlaceDeckCamera();
            }
            crew.Tick(deckEye,yaw,deckCrouch);
            if (lastCount!=crew.Count || lastRevision!=link.Lab.Revision)
            {
                lastCount=crew.Count;
                UpdateBalance();
                ShowCrewStatus();
            }
            footHud.gameObject.SetActive(page==null && !link.Aboard);
            boarding.gameObject.SetActive(page==null && link.Aboard);
            if (page!=null) return;
            if (link.Aboard)
            {
                UpdateBoarding();
                return;
            }
            bool kiosk=StationView.AtTerminal(deckEye);
            crewMarkers.Draw(view.Camera,crew.Suits);
            int nearby=NearbyActivity();
            string exhibit=ExhibitHint(ExhibitAt(deckEye));
            int place=SeatHint();
            bool close=place>=0 || nearby>=0 || AtWardrobe(deckEye) || kiosk || StationView.AtHatch(deckEye) || exhibit!=null;
            beacon.gameObject.SetActive(close);
            if (close)
            {
                float hintWidth=nearby>=0 && nearby<3?514:365;
                beacon.sizeDelta=new Vector2(hintWidth,43);
                marker.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,hintWidth-12);
                beacon.anchoredPosition=new Vector2(0,100-canvas.rect.height*.5f);
                marker.text=place>=0 ? (club.Free(place)?"E     Сесть на "+StationSeats.All[place].Name:"Место занято") :
                    AtWardrobe(deckEye) ? "E     Открыть гардероб" : nearby>=0 ? GameHint(nearby) :
                    kiosk ? "E     Открыть улучшения" : exhibit ?? "E     Войти в челнок";
            }
        }

        private void Update()
        {
            if (run.Loading) return;
            if (observation==null) view.Globe.Rotate(Vector3.up,Time.deltaTime*(mainMenu ? 1.6f : .45f));
            if (mainMenu) MenuUpdate();
            else
            {
                if (link.Target==Stage.Hub)
                {
                    view.ApplyGlobeMap(link.GlobeMap);
                    if (boardMap!=link.GlobeMap) UpdateGardenSignal();
                }
                Walk();
            }
        }

        private void LateUpdate()
        {
            if (!mainMenu && view!=null) view.LightDeck(active!=null || dresser!=null,deckEye,crew,!link.Aboard);
        }

        private void OnDestroy()
        {
            ReleaseBench();
            photos?.Dispose();
            if (rounded!=null) { Destroy(rounded.texture); Destroy(rounded); }
            foreach (var texture in gradients) if (texture!=null) Destroy(texture);
            fitting?.Dispose();
            pieces?.Dispose();
            playerView?.Dispose();
            view?.Dispose();
            if (face!=null)
            {
                Destroy(face.material);
                foreach(var atlas in face.atlasTextures) Destroy(atlas);
                Destroy(face);
            }
        }
    }
}
