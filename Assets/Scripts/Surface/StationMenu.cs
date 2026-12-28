using System;
using System.Collections.Generic;
using LittlePlanet.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using TMPro;

namespace LittlePlanet.PlanetSystem
{
    internal sealed partial class StationScene
    {
        private enum ScreenMode { Home, Play, Join, Options }
        private ScreenMode mode;
        private bool openGames;
        private int offset;
        private TMP_InputField search, roomCode;
        private TMP_Text[] rows;
        private TMP_Text friendsTab, publicTab, listStatus, prev, next;
        private readonly List<PlanetLobby> results=new();
        private float refreshAt, nextFriendRefresh;
        private bool requested;
        private uint inviteRevision;
        private GameObject launchInvite;
        private Vector2 framedSize;

        // The home canvas sits beyond the opaque globe. The same sphere blocks
        // pointer rays. Dialogs move in front of it and keep their full hit area.
        private void SetMenuDepth(bool behind)
        {
            var layer=canvas.GetComponent<Canvas>();
            layer.worldCamera=view.Camera;
            layer.renderMode=RenderMode.ScreenSpaceCamera;
            layer.planeDistance=behind ? 80 : 1;
            canvas.GetComponent<GraphicRaycaster>().blockingObjects=behind
                ? GraphicRaycaster.BlockingObjects.ThreeD : GraphicRaycaster.BlockingObjects.None;
        }

        private void FrameHome()
        {
            var size=canvas.rect.size;
            if (size.y<=0 || size==framedSize) return;
            framedSize=size;
            float scale=Mathf.Min(1,size.y/760);
            float left=size.x*.085f;
            float radius=Mathf.Max(size.y*.61f,size.x*.405f);
            float limb=left+390*scale;
            float units=2*view.Camera.orthographicSize/size.y;
            view.Globe.localScale=Vector3.one*(radius*units);
            view.Globe.position=new Vector3((limb+radius-size.x*.5f)*units,46*scale*units,40);
            if (mode!=ScreenMode.Home) return;
            page.localScale=Vector3.one*scale;
            page.anchoredPosition=new Vector2(left+245*scale,0);
        }

        private TMP_Text HomeChoice(string label,float y,UnityEngine.Events.UnityAction click,bool primary=false)
        {
            // Extend only the background under the limb, keeping captions aligned.
            var text=Choice(label,42,y,552,click,primary);
            text.rectTransform.anchoredPosition=new Vector2(-85,0);
            text.rectTransform.sizeDelta=new Vector2(350,text.rectTransform.sizeDelta.y);
            return text;
        }

        private void Home()
        {
            ClearPage();
            mode=ScreenMode.Home;
            SetMenuDepth(true);
            page=Box(canvas,"Main menu",0,0,490,700,new Vector2(0,.5f));
            framedSize=Vector2.zero;
            FrameHome();
            Symbol(page,EclipseGlyph.Shape.Star,-203,232,69,69,Gold);
            Caption(page,"L I T T L E",47,229,384,24,Ice,TextAlignmentOptions.Left);
            Caption(page,"PLANET",0,145,490,89,Color.white,TextAlignmentOptions.Left);
            Symbol(page,EclipseGlyph.Shape.Horizon,-12,71,520,8,Ice);
            HomeChoice(WorldSave.FlightPreview ? "Проверка полётов" : WorldSave.TreePreview ? "Первое дерево" :
                WorldSave.GardenPreview ? "Живая планета" : WorldSave.ClimatePreview ? "Открытие полюсов" : "Играть",0,Play,true);
            if (!WorldSave.Preview) HomeChoice("Присоединиться",-72,()=>Browse(false));
            HomeChoice("Настройки",WorldSave.Preview ? -72 : -144,Options);
            HomeChoice("Выход",WorldSave.Preview ? -144 : -216,Quit);
            launchInvite=HomeChoice("Войти по приглашению",-288,()=>{
                if (!steam.IsAvailable) notice.text="Для входа нужен Steam";
                else Join(steam.LaunchLobby);
            },true).transform.parent.gameObject;
            launchInvite.SetActive(!WorldSave.Preview && steam.LaunchLobby!=0);
            string hint=WorldSave.FlightPreview ? $"Без сохранения   ·   {WorldSave.FlightBudget} науки на улучшения" :
                WorldSave.ClimatePreview ? "Без сохранения   ·   Шесть площадок для высадки" :
                WorldSave.TreePreview ? "Проверка без сохранения   ·   Инструменты открыты" :
                PlanetLayout.Active.IsTrial ? $"Тест радиуса   ·   {PlanetLayout.Radius:0} м   ·   Отдельный мир" : "";
            notice=Caption(page,hint,-20,-344,440,16,Ice,TextAlignmentOptions.Left);
        }

        private void Play()
        {
            if (WorldSave.Preview)
            {
                if (Busy()) return;
                run.PendingWorld=WorldSave.ReadPreview(link.Duration);
                if (run.PendingWorld==null)
                {
                    notice.text=WorldSave.TreePreview ? "Не удалось загрузить пример FirstTree.world" :
                        WorldSave.GardenPreview ? "Не удалось загрузить Garden.world" :
                        WorldSave.ClimatePreview ? "Не удалось загрузить Climate.world" : "Не удалось начать проверку";
                    return;
                }
                link.Go(Stage.Hub);
                return;
            }
            mode=ScreenMode.Play;
            if (!WorldSave.Exists) { SelectAccess(null); return; }
            Panel("Экспедиция",610,490);
            Caption(page,"Мир хранится у хоста на этом компьютере",0,113,548,17,Ice);
            Choice("Продолжить мир",0,42,460,()=>{
                var save=WorldSave.Load(out bool recovered);
                if (save==null) { notice.text="Сохранение и резервная копия недоступны"; return; }
                SelectAccess(save);
                if (recovered) notice.text="Загружена резервная копия";
            },true);
            Choice("Новый мир",0,-28,460,ConfirmNew);
            Choice("Назад",0,-184,234,Back);
        }

        private void ConfirmNew()
        {
            Panel("Начать новый мир?",620,420);
            Caption(page,"Первое сохранение нового мира заменит прежний прогресс.",0,65,568,17,Ice);
            Choice("Начать заново",0,-9,410,()=>SelectAccess(null));
            Choice("Назад",0,-151,234,Play);
        }

        private void SelectAccess(WorldSave save)
        {
            Panel(save==null ? "Новая экспедиция" : $"Продолжить   ·   Смена {save.Shift+1:00}",610,526);
            Caption(page,$"Орбитальная станция    ·    до {steam.MaxPlayers} игроков",0,139,554,17,Ice);
            Choice("В одиночку",0,67,460,()=>{
                if (Busy()) return;
                run.PendingWorld=save;
                link.Go(Stage.Hub);
            },true);
            Choice("Только для друзей",0,-2,460,()=>Host(LobbyAccessMode.FriendsOnly,save));
            Choice("Открытая игра",0,-71,460,()=>Host(LobbyAccessMode.Public,save));
            Choice("Назад",0,-209,234,()=>{ if (WorldSave.Exists && !Busy()) Play(); else Back(); });
            if (!steam.IsAvailable) notice.text="Для кооператива запусти Steam и перезапусти игру";
        }

        private void Host(LobbyAccessMode access,WorldSave save)
        {
            if (Busy() || !steam.IsAvailable) return;
            run.PendingWorld=save;
            requested=true;
            steam.Host("Орбитальная станция",access);
        }

        private TMP_InputField Field(string placeholder,float x,float y,float width,bool numeric=false)
        {
            var r=Box(page,placeholder,x,y,width,49);
            var bg=Paint(r,new Color(.18f,.31f,.43f,.33f),true);
            var field=r.gameObject.AddComponent<TMP_InputField>();
            field.targetGraphic=bg;
            var area=Box(r,"Viewport",0,0,width-24,44);
            area.gameObject.AddComponent<RectMask2D>();
            field.textViewport=area;
            field.textComponent=Caption(area,"",0,0,width-24,17,Color.white,TextAlignmentOptions.Left);
            field.textComponent.overflowMode=TextOverflowModes.Overflow;
            field.placeholder=Caption(area,placeholder,0,0,width-24,17,Ice,TextAlignmentOptions.Left);
            field.richText=false;
            field.characterLimit=numeric ? 20 : 48;
            if (numeric) field.characterValidation=TMP_InputField.CharacterValidation.Digit;
            return field;
        }

        private void Browse(bool showPublic)
        {
            mode=ScreenMode.Join;
            Panel("Присоединиться",832,760);
            friendsTab=Choice("Друзья",-243,242,235,()=>List(false));
            publicTab=Choice("Открытые игры",0,242,235,()=>List(true));
            Choice("Обновить",243,242,235,()=>List(openGames));
            search=Field("Поиск по имени хоста или названию",0,175,722);
            search.onValueChanged.AddListener(_=>{offset=0;refreshAt=0;});
            rows=new TMP_Text[4];
            for (int i=0;i<rows.Length;i++)
            {
                int row=i;
                rows[i]=Choice("Сессия "+i,0,106-i*60,722,()=>{
                    if (offset+row<results.Count) Join(results[offset+row].LobbyId);
                });
            }
            listStatus=Caption(page,"",0,-143,472,16,Ice);
            prev=Choice("<",-316,-143,88,()=>{offset-=4;refreshAt=0;});
            next=Choice(">",316,-143,88,()=>{offset+=4;refreshAt=0;});
            roomCode=Field("Код лобби Steam",-115,-215,492,true);
            Choice("Войти по коду",258,-215,207,()=>{
                if (!ulong.TryParse(roomCode.text,out ulong lobby) || lobby==0)
                    notice.text="Проверь код лобби";
                else Join(lobby);
            },true);
            Choice("Назад",0,-329,220,Back);
            List(showPublic);
        }

        private void List(bool showPublic)
        {
            openGames=showPublic;
            steam.SetPublicDiscovery(showPublic);
            if (showPublic) steam.RefreshPublic();
            else nextFriendRefresh=0;
            friendsTab.color=showPublic ? Ice : Gold;
            publicTab.color=showPublic ? Gold : Ice;
            offset=0;
            refreshAt=0;
            notice.text="";
            FillRows();
        }

        private void FillRows()
        {
            refreshAt=Time.unscaledTime+.35f;
            if (!openGames && steam.IsAvailable && !Busy() && Time.unscaledTime>=nextFriendRefresh)
            {
                nextFriendRefresh=Time.unscaledTime+5;
                steam.RefreshFriends();
            }
            results.Clear();
            string filter=search.text.Trim();
            foreach (var room in openGames ? steam.PublicWorlds : steam.Friends)
            {
                if (room.Name.IndexOf(filter,StringComparison.CurrentCultureIgnoreCase)>=0 ||
                    room.WorldName.IndexOf(filter,StringComparison.CurrentCultureIgnoreCase)>=0)
                    results.Add(room);
            }
            offset=Mathf.Clamp(offset,0,Math.Max(0,(results.Count-1)/4*4));
            for(int i=0;i<rows.Length;i++)
            {
                var t=rows[i];
                bool active=offset+i<results.Count;
                t.transform.parent.gameObject.SetActive(active);
                if (!active) continue;
                var room=results[offset+i];
                string name=room.Name.Replace('\n',' ').Replace('\r',' ');
                if (name.Length>24) name=name.Substring(0,23)+"…";
                string seats=room.Capacity>0 ? $"{room.Members}/{room.Capacity}" : "";
                t.text=$"{name}      {room.WorldName}     {seats}       Войти";
            }
            prev.transform.parent.gameObject.SetActive(offset>0);
            next.transform.parent.gameObject.SetActive(offset+4<results.Count);
            listStatus.text=!steam.IsAvailable ? "Steam недоступен" :
                results.Count>0 ? $"{offset/4+1}   /   {(results.Count+3)/4}" :
                openGames && steam.PublicSearchFailed ? "Не удалось обновить список" :
                (openGames ? steam.FindingPublic : steam.FindingFriends) ? "Поиск сессий…" : "Нет доступных сессий";
        }

        private void Join(ulong id)
        {
            if (Busy() || !steam.IsAvailable) return;
            requested=true;
            steam.Join(id);
        }

        private bool Busy() => steam.IsBusy || steam.HasLobby || link.Target!=Stage.Menu;

        private void Options()
        {
            mode=ScreenMode.Options;
            Panel("Настройки",580,520);
            var monitor=Caption(page,"",0,105,335,18);
            MonitorChoice.Show(monitor);
            var speed=Caption(page,"",0,23,335,18);
            var fov=Caption(page,"",0,-59,335,18);
            void Adjust(int direction)
            {
                PlayerPrefs.SetFloat("LookSpeed",Mathf.Clamp(Expedition.Sensitivity+direction*.1f,.2f,3));
                speed.text=$"Мышь     {Expedition.Sensitivity:0.0}×";
            }
            void Angle(int direction)
            {
                PlayerPrefs.SetInt("FieldOfView",Mathf.Clamp(Expedition.Fov+direction*2,55,95));
                fov.text=$"Угол обзора     {Expedition.Fov}°";
            }
            foreach (int d in new[]{-1,1})
            {
                Choice(d<0 ? "<" : ">",d*205,105,66,()=>MonitorChoice.Cycle(monitor,d));
                Choice(d<0 ? "−" : "+",d*205,23,66,()=>Adjust(d));
                Choice(d<0 ? "−" : "+",d*205,-59,66,()=>Angle(d));
            }
            Adjust(0);
            Angle(0);
            Choice("Назад",0,-198,238,()=>{ if (mainMenu) Back(); else Pause(); });
        }

        private void Back()
        {
            run.PendingWorld=null;
            if (steam.IsBusy || steam.HasLobby) run.Leave();
            requested=false;
            Home();
        }

        private void MenuUpdate()
        {
            FrameHome();
            if (BugReportWindow.Current!=null)
            {
                if (Keyboard.current!=null && Keyboard.current.escapeKey.wasPressedThisFrame && !steam.OverlayActive)
                    BugReportWindow.Current.Close();
                return;
            }
            if (mode==ScreenMode.Home && !Busy() && !steam.OverlayActive &&
                Keyboard.current!=null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                SetMenuDepth(false);
                BugReportWindow.Show(canvas,face,()=>SetMenuDepth(true));
                return;
            }
            if (mode==ScreenMode.Home) launchInvite.SetActive(!WorldSave.Preview && steam.LaunchLobby!=0);
            if (steam.InvitationJoinRevision!=inviteRevision)
            {
                inviteRevision=steam.InvitationJoinRevision;
                requested=true;
            }
            if (Keyboard.current!=null && Keyboard.current.escapeKey.wasPressedThisFrame &&
                !steam.OverlayActive && (mode!=ScreenMode.Home || Busy())) Back();
            if (mode==ScreenMode.Join && Time.unscaledTime>=refreshAt) FillRows();
            if (Busy())
                notice.text=steam.IsBusy ? "Подключение к Steam…" : "Загрузка экспедиции…";
            else if (requested)
            {
                run.PendingWorld=null;
                notice.text=steam.JoinFailure switch
                {
                    JoinFailureKind.InvalidCode=>"Проверь код лобби",
                    JoinFailureKind.Full=>"Лобби заполнено",
                    JoinFailureKind.Incompatible=>"Нужна та же версия игры, что и у хоста",
                    JoinFailureKind.FriendsOnly=>"Сессия открыта только друзьям хоста",
                    JoinFailureKind.None=>"Не удалось создать лобби",
                    _=>"Не удалось подключиться к хосту"
                };
                requested=false;
            }
            else if (mode==ScreenMode.Home && notice.text.Length==0)
                notice.text=steam.IsAvailable ? "Steam    ·    в сети" : "Автономный режим";
        }

        private static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying=false;
#else
            Application.Quit();
#endif
        }
    }
}
