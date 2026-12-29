using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace LittlePlanet.PlanetSystem
{
    internal sealed partial class StationScene
    {
        private StationClub club;
        private ClubView pieces;
        private RectTransform matchUi,powerBar,powerFill;
        private TMP_Text matchTip;
        private static readonly string[] Tables={"Аэрохоккей","Шашки","Дартс"};
        private ClubMatch active;
        private int selected=-1;
        private bool charging;
        private RectTransform dartSight;
        private float chargeStart;
        private uint seenVersion;
        private float lastThrow;
        private readonly string[] players=new string[2];

        private void SetupClub()
        {
            pieces=new ClubView(transform);
            for (int i=0;i<20;i++)
            {
                float angle=i*Mathf.PI*.1f;
                var number=Box(transform,"Dart score",0,0,100,60);
                var c=number.gameObject.AddComponent<Canvas>();
                c.renderMode=RenderMode.WorldSpace;
                c.worldCamera=view.Camera;
                number.localScale=Vector3.one*.00176f;
                number.localPosition=ClubView.Target+new Vector3(Mathf.Sin(angle),Mathf.Cos(angle),-.04f)*.549f;
                Caption(number,ClubMatch.Ring[i].ToString(),0,0,88,36);
            }
            archiveSign=AccessSign("МУЗЕЙ",new(-8.74f,4.211f,-2.95f),2.35f);
            gardenSign=AccessSign("ОРАНЖЕРЕЯ",new(12.85f,5.291f,StationClub.GardenZ-.48f),2.87f);
            // The blade sign hangs across the approach, above jumping head height.
            for (int side=-1;side<=1;side+=2)
            {
                var sign=view.ScreenPanel("Garden wayfinding",new Vector3(10.73f+side*.099f,3.96f,6.196f),
                    Quaternion.Euler(0,-90*side,0),new Vector2(458,110),.00375f);
                Caption(sign,"ОРАНЖЕРЕЯ",0,0,452,54,Color.white).characterSpacing=3;
            }
            RoomSign("ШЛЮЗ   01",new(4.25f,5.154f,-9.51f),2.52f,true,true);
            RoomSign("МАСТЕРСКАЯ",new(14.32f,5.057f,3.455f),4.1f,true);
            RoomSign("ИГРОВАЯ",new(0,6.202f,6.042f),2.96f,true);
            RoomSign("WC",new(-6.87f,3.99f,11.55f),.91f);
            matchUi=Box(canvas,"Match",0,0,0,0);
            matchUi.anchorMin=Vector2.zero;
            matchUi.anchorMax=Vector2.one;
            SetupMatchPanels();
            powerBar=Box(matchUi,"Power",0,111,412,22,new(.5f,0));
            Paint(powerBar,Ink);
            powerFill=Box(powerBar,"Strength",0,0,0,12,new(0,.5f));
            powerFill.pivot=new Vector2(0,.5f);
            Paint(powerFill,Gold);
            Paint(Box(powerBar,"Sweet spot",33,0,7,22),new Color(.3f,1,.7f));
            dartSight=Box(matchUi,"Aim",0,0,0,0);
            for (int i=0;i<4;i++)
            {
                var tick=Box(dartSight,"Tick",0,0,5,12);
                tick.localRotation=Quaternion.Euler(0,0,90*i);
                tick.anchoredPosition=tick.up*12;
                Paint(tick,Ink);
                Paint(Box(tick,"Light",0,0,2,9),Color.white);
            }
            dartSight.gameObject.SetActive(false);
            matchUi.gameObject.SetActive(false);
        }

        private TMP_Text archiveSign,gardenSign;

        private TMP_Text AccessSign(string label,Vector3 position,float width)
        {
            var panel=Box(transform,label,0,0,524,205);
            var sign=panel.gameObject.AddComponent<Canvas>();
            sign.renderMode=RenderMode.WorldSpace;
            sign.worldCamera=view.Camera;
            panel.localPosition=position;
            panel.localScale=Vector3.one*(width/524);
            Caption(panel,label,0,28,507,54,Color.white).characterSpacing=5;
            return Caption(panel,"",0,-36,506,31,Gold);
        }

        private bool museumShown,gardenShown;
        private void UpdateRoomLabels()
        {
            museumShown=club.MuseumOpen;
            gardenShown=club.GardenOpen;
            bool archive=club.MuseumUnlocked || museumShown, garden=club.GardenUnlocked || gardenShown;
            archiveSign.text=archive ? "ДОСТУП ОТКРЫТ" : "ПОСЛЕ ПЕРВОЙ СМЕНЫ";
            gardenSign.text=garden ? "ДОСТУП ОТКРЫТ" : $"РАСТОПИТЕ {IceOcean.UnlockPercent} % ЛЬДА";
            archiveSign.color=archive ? Ice : Gold;
            gardenSign.color=garden ? Ice : Gold;
            museumNote.text=museumShown ? "Музей открыт" : archive ? "Музей у спирали   ·   E у двери" : "Музей после первой смены";
            gardenNote.text=gardenShown ? "Оранжерея открыта" : garden ? "Оранжерея наверху   ·   E у двери" : $"Оранжерея при {IceOcean.UnlockPercent} %";
        }

        private void RoomSign(string label,Vector3 position,float width,bool light=false,bool reverse=false)
        {
            var panel=Box(transform,label,0,0,524,90);
            var sign=panel.gameObject.AddComponent<Canvas>();
            sign.renderMode=RenderMode.WorldSpace;
            sign.worldCamera=view.Camera;
            panel.localPosition=position;
            panel.localScale=Vector3.one*(width/524);
            if (reverse) panel.localRotation=Quaternion.Euler(0,180,0);
            Caption(panel,label,0,0,510,label=="WC"?90:61,light?Color.white:Ink).characterSpacing=5;
        }

        private string GameHint(int index)
        {
            if (index==1 && club.StoolsBusy) return "Шашки    ·    Пуфик занят";
            if (index==3) return club.Open?"E    Закрыть санузел":"E    Открыть санузел";
            if (index==StationClub.MuseumDoor)
                return club.MuseumUnlocked ? "E    Открыть музей" : "Музей после первой смены";
            if (index==StationClub.GardenDoor)
                return club.GardenUnlocked ? "E    Открыть оранжерею" : $"Растопите {IceOcean.UnlockPercent} % льда";
            var game=club.Games[index];
            if (game.Waiting) return "E    Вступить    ·    "+Tables[index]+"    ·    1 / 2";
            if (game.Seats[1]!=ClubMatch.Empty)
                return $"E    Смотреть    ·    {Tables[index]}    {game.ScoreFor(0)} : {game.ScoreFor(1)}";
            return "E    "+Tables[index]+"    ·    Выбор режима";
        }

        private bool choosing,watching;
        private float requestedAt;
        private void OpenTable(int index)
        {
            if (index==1 && club.StoolsBusy) return;
            var game=club.Games[index];
            if (game.Waiting)
            {
                club.Request(index,ClubAction.Join);
                return;
            }
            FocusGame(game,0);
            watching=game.Seats[1]!=ClubMatch.Empty;
            sideCamera=watching && game.Game!=Table.Darts;
            choosing=!watching;
            if (choosing) ShowModes(game);
        }

        private void PickMode(bool pair)
        {
            if (!choosing || active==null || active.Seats[0]!=ClubMatch.Empty || pair && club.Solo) return;
            if (!link.Leader) crew.Tick(deckEye,yaw,deckCrouch,true);
            club.Request((int)active.Game,pair ? ClubAction.Join : ClubAction.Practice);
            requestedAt=Time.unscaledTime;
        }

        private void ExitTable()
        {
            if (active!=null && active.Seat(club.Me)>=0)
            {
                club.Request((int)active.Game,ClubAction.Leave);
                if (!link.Leader) { leavingTable=active; requestedAt=Time.unscaledTime; }
            }
            CloseGame();
        }

        private ClubMatch leavingTable;
        private bool AtTable(Keyboard keys,ClubMatch game)
        {
            if (leavingTable!=null)
            {
                if (game==leavingTable && Time.unscaledTime-requestedAt<1) return true;
                leavingTable=null;
            }
            if (game==null && active==null) return false;
            bool input=!steam.OverlayActive && Application.isFocused && keys!=null;
            if (input && keys.escapeKey.wasPressedThisFrame)
            {
                if (active!=null) ExitTable();
                else if (game!=null) club.Request((int)game.Game,ClubAction.Leave);
                return true;
            }
            if (game!=null)
            {
                if (page!=null) ClearPage();
                if (active!=game || choosing || watching) FocusGame(game,game.Seat(club.Me));
                UpdateGame(keys,game);
            }
            else if (showingResult)
            {
                // Keep my own result readable even when the other player has already left.
                AnimateResult();
            }
            else if (choosing)
            {
                if (active.Seats[0]!=ClubMatch.Empty) CloseGame();
                else if (input && Time.unscaledTime-requestedAt>.3f)
                {
                    if (keys.digit1Key.wasPressedThisFrame || keys.numpad1Key.wasPressedThisFrame) PickMode(false);
                    if (keys.digit2Key.wasPressedThisFrame || keys.numpad2Key.wasPressedThisFrame) PickMode(true);
                }
            }
            else if (watching && active.Seats[1]!=ClubMatch.Empty) UpdateGame(keys,active);
            else CloseGame();
            return true;
        }

        private void CloseGame()
        {
            seatedSuit?.LeaveFurniture();
            active=null;
            choosing=watching=showingResult=false;
            matchUi.gameObject.SetActive(false);
            deckHeader.gameObject.SetActive(true);
            footHud.gameObject.SetActive(true);
            focused=false;
            view.Camera.fieldOfView=Expedition.Fov;
            crew.Visible(true);
            PlaceDeckCamera();
        }

        private void FocusGame(ClubMatch game,int side)
        {
            sideCamera=false;
            intro=game.Game==Table.Checkers && game.Seat(club.Me)>=0 ? 1.38f : 0;
            active=game;
            choosing=watching=showingResult=false;
            requestedAt=-10;
            ResetMatchPanels();
            playerView.Hide();
            crew.Visible(false);
            footHud.gameObject.SetActive(false);
            deckHeader.gameObject.SetActive(false);
            matchUi.gameObject.SetActive(true);
            charging=false;
            selected=-1;
            seenVersion=uint.MaxValue;
            lastThrow=-10;
            Cursor.lockState=CursorLockMode.None;
            Cursor.visible=true;
            if (game.Game==Table.Darts) DartCamera(game,game.Seat(club.Me));
            else TableCamera(game,side,false);
        }

        private void ShowDartSight(Vector2 aim)
        {
            var v=view.Camera.WorldToViewportPoint(ClubView.Target+(Vector3)Vector2.ClampMagnitude(aim,.76f));
            dartSight.anchoredPosition=Vector2.Scale(new Vector2(v.x-.5f,v.y-.5f),matchUi.rect.size);
            dartSight.gameObject.SetActive(true);
        }

        private void UpdateGame(Keyboard keys,ClubMatch game)
        {
            var mouse=Mouse.current;
            bool input=!steam.OverlayActive && Application.isFocused && keys!=null;
            int side=game.Seat(club.Me);
            bool darts=game.Game==Table.Darts;
            ShowPlayers(game,keys,input);
            if (intro>0) input=false;
            if (game.Version!=seenVersion)
            {
                bool first=seenVersion==uint.MaxValue;
                seenVersion=game.Version;
                selected=game.Board.Forced;
                if (game.Throws>0 && !game.Drawing && game.Delay>0) lastThrow=Time.unscaledTime;
                for (int i=0;i<2;i++)
                {
                    var id=game.Seats[i];
                    players[i]=i==side?"Вы":id==ClubMatch.Bot?"Бортовой ИИ":id==ClubMatch.Empty?"Свободно":
                        steam.GetPersonaName(id)??"Игрок "+(i+1);
                }
                UpdateScores(game,side,first);
            }
            powerBar.gameObject.SetActive(false);
            dartSight.gameObject.SetActive(false);
            bool aiming=darts && game.Playing && side==game.Turn && game.Drawing && game.Delay<=0 && !pickupView;
            if (darts) Cursor.visible=!aiming;
            if (game.Result>=0)
            {
                AnimateResult();
                return;
            }
            if (!game.Playing)
            {
                AnimateWaiting();
                if (input && keys.tKey.wasPressedThisFrame) club.Request((int)game.Game,ClubAction.Practice);
                return;
            }
            AnimateScores(game);
            if (watching)
            {
                matchTip.text="Наблюдение     ·     "+(game.Game==Table.Hockey?"Матч идёт":"Ходит "+players[darts?game.Thrower:game.Turn])+"     ·     C   Вид     ·     Esc   Выйти";
                return;
            }
            input&=mouse!=null;
            Ray ray=view.Camera.ScreenPointToRay(mouse==null?Vector2.zero:mouse.position.ReadValue());
            var plane=darts?new Plane(Vector3.back,ClubView.Target):
                new Plane(Vector3.up,game.Game==Table.Checkers?ClubView.Board:ClubView.Ice);
            if (!plane.Raycast(ray,out float distance) && !(darts && pickupView)) return;
            var p=darts && pickupView ? ClubView.Target : ray.GetPoint(distance);
            if (game.Game==Table.Hockey)
            {
                matchTip.text=(side==0?"Красная бита":"Синяя бита")+"    ·    Мышь на своей половине    ·    C   Вид    ·    Esc   Выйти";
                p-=ClubView.Ice;
                if (input) club.Request(0,ClubAction.Aim,new Vector2(p.x,p.z));
                return;
            }
            if (game.Turn!=side)
            {
                matchTip.text="Ход соперника     ·     C   Вид     ·     Esc   Выйти";
                return;
            }
            if (!input) charging=false;
            if (darts)
            {
                if (game.Delay>0)
                {
                    charging=false;
                    matchTip.text=(game.Drawing?"Бросок":"Смена игрока")+"    ·    C   Вид    ·    Esc   Выйти";
                    return;
                }
                Vector2 aim=p-ClubView.Target;
                int left=ClubMatch.DartsPerPlayer-game.Throws/2;
                if (!game.Drawing)
                {
                    matchTip.text=$"E   Взять дротик    ·    Осталось {left}    ·    C   Вид    ·    Esc   Выйти";
                    if (input && keys.eKey.wasPressedThisFrame) club.Request(2,ClubAction.TakeDart,aim);
                    return;
                }
                if (pickupView)
                {
                    matchTip.text="Берём дротик";
                    charging=false;
                    return;
                }
                ShowDartSight(aim);
                powerBar.gameObject.SetActive(true);
                matchTip.text="Мышь   Прицел    ·    Зажмите ЛКМ и отпустите на метке    ·    C   Вид    ·    Esc   Выйти";
                if (input && !charging && mouse.leftButton.isPressed) { charging=true; chargeStart=Time.unscaledTime; }
                float force=charging?Mathf.PingPong((Time.unscaledTime-chargeStart)*.93f,1):0;
                powerFill.sizeDelta=new Vector2(412*force,12);
                if (charging && mouse.leftButton.wasReleasedThisFrame)
                {
                    club.Request(2,ClubAction.Throw,aim,force);
                    charging=false;
                }
                else if (input) club.Request(2,ClubAction.Aim,aim,force);
                return;
            }
            var board=game.Board;
            matchTip.text=(board.Forced>=0?"Продолжайте взятие":board.Moves.Count>0 && board.Moves[0].take>=0?"Взятие обязательно":"Ваш ход")+
                "     ·     ЛКМ   Шашка и клетка     ·     C   Вид     ·     Esc   Выйти";
            if (!input || pieces.Moving || !mouse.leftButton.wasPressedThisFrame) return;
            p-=ClubView.Board;
            int x=Mathf.FloorToInt(p.x/.145f+4), y=Mathf.FloorToInt(p.z/.145f+4);
            if ((uint)x>=8 || (uint)y>=8) return;
            int target=x+y*8;
            foreach (var m in board.Moves)
            {
                if (m.from==target) { selected=target; return; }
                if (m.from==selected && m.to==target)
                {
                    club.Request(1,ClubAction.Move,new Vector2(selected,target));
                    return;
                }
            }
            selected=board.Forced;
        }
    }
}
