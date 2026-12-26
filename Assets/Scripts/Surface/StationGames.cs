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
        private TMP_Text matchTitle,matchStatus,matchTip;
        private static readonly string[] Tables={"Аэрохоккей","Шашки","Дартс"};
        private ClubMatch active;
        private int selected=-1;
        private bool dartReady,charging;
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
            gardenSign=AccessSign("ОРАНЖЕРЕЯ",new(12.85f,5.291f,5.99f),2.87f);
            RoomSign("ШЛЮЗ   01",new(4.25f,5.154f,-9.51f),2.52f,true,true);
            RoomSign("МАСТЕРСКАЯ",new(14.32f,5.057f,3.455f),4.1f,true);
            RoomSign("ИГРОВАЯ",new(0,6.202f,6.042f),2.96f,true);
            RoomSign("WC",new(-6.87f,3.99f,11.55f),.91f);
            matchUi=Box(canvas,"Match",0,0,0,0);
            matchUi.anchorMin=Vector2.zero;
            matchUi.anchorMax=Vector2.one;
            var bar=Box(matchUi,"Score",0,-57,720,94,new(.5f,1));
            Paint(bar,Ink);
            matchTitle=Caption(bar,"",0,20,690,21,Gold);
            matchStatus=Caption(bar,"",0,-17,690,22);
            var tips=Box(matchUi,"Controls",0,48,950,58,new(.5f,0));
            Paint(tips,Ink);
            matchTip=Caption(tips,"",0,0,922,19);
            powerBar=Box(matchUi,"Power",0,111,412,22,new(.5f,0));
            Paint(powerBar,Ink);
            powerFill=Box(powerBar,"Strength",0,0,0,12,new(0,.5f));
            powerFill.pivot=new Vector2(0,.5f);
            Paint(powerFill,Gold);
            Paint(Box(powerBar,"Sweet spot",33,0,7,22),new Color(.3f,1,.7f));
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

        private void UpdateRoomLabels()
        {
            archiveSign.text=club.MuseumUnlocked ? "ДОСТУП ОТКРЫТ" : "ПОСЛЕ ПЕРВОЙ СМЕНЫ";
            gardenSign.text=club.GardenUnlocked ? "ДОСТУП ОТКРЫТ" : $"РАСТОПИТЕ {Number(IceOcean.UnlockFraction*100)}% ЛЬДА";
            archiveSign.color=club.MuseumUnlocked ? Ice : Gold;
            gardenSign.color=club.GardenUnlocked ? Ice : Gold;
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
            if (index==3) return club.Open?"E    Закрыть санузел":"E    Открыть санузел";
            if (index==StationClub.MuseumDoor)
                return club.MuseumUnlocked ? "E    Открыть музей" : "Музей после первой смены";
            if (index==StationClub.GardenDoor)
                return club.GardenUnlocked ? "E    Открыть оранжерею" : $"Растопите {Number(IceOcean.UnlockFraction*100)} % льда";
            var game=club.Games[index];
            if (game.Seats[1]!=ClubMatch.Empty) return Tables[index]+"   ·   Занято";
            if (game.Seats[0]!=ClubMatch.Empty) return "E    Вступить   ·   "+Tables[index];
            return "E    "+Tables[index]+(club.Solo?"   ·   Тренировка":"   ·   1 на 1");
        }

        private void CloseGame()
        {
            active=null;
            pieces.HoldDart(false,0);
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
            active=game;
            playerView.Hide();
            crew.Visible(false);
            footHud.gameObject.SetActive(false);
            deckHeader.gameObject.SetActive(false);
            matchUi.gameObject.SetActive(true);
            charging=dartReady=false;
            selected=-1;
            seenVersion=uint.MaxValue;
            lastThrow=-10;
            Cursor.lockState=CursorLockMode.None;
            Cursor.visible=true;
            var cam=view.Camera;
            if (game.Game==Table.Darts)
            {
                cam.transform.SetPositionAndRotation(ClubView.Target+Vector3.back*2.99f,Quaternion.identity);
                cam.fieldOfView=34;
            }
            else
            {
                bool hockey=game.Game==Table.Hockey;
                Vector3 target=hockey?ClubView.Ice:ClubView.Board;
                cam.transform.SetPositionAndRotation(target+Vector3.up*(hockey?2.40f:1.62f),
                    Quaternion.Euler(90,side==0?0:180,0));
                cam.fieldOfView=hockey?91:55;
            }
        }

        private void UpdateGame(Keyboard keys,ClubMatch game)
        {
            var mouse=Mouse.current;
            bool input=!steam.OverlayActive && Application.isFocused && keys!=null;
            int side=game.Seat(club.Me);
            if (active!=game) FocusGame(game,side);
            bool darts=game.Game==Table.Darts;
            if (input && keys.escapeKey.wasPressedThisFrame)
            {
                club.Request((int)game.Game,ClubAction.Leave);
                return;
            }
            if (game.Version!=seenVersion)
            {
                seenVersion=game.Version;
                selected=game.Board.Forced;
                if (game.Throws>0) lastThrow=Time.unscaledTime;
                for (int i=0;i<2;i++)
                {
                    var id=game.Seats[i];
                    players[i]=i==side?"Вы":id==ClubMatch.Bot?"Бортовой ИИ":id==ClubMatch.Empty?"…":steam.GetPersonaName(id)??"Гость";
                    if (players[i].Length>15) players[i]=players[i].Substring(0,14)+"…";
                }
            }
            pieces.HoldDart(darts && dartReady && game.Playing && game.Turn==side,side);
            powerBar.gameObject.SetActive(false);
            matchTitle.text=Tables[(int)game.Game]+"     /     "+(darts?"10 бросков каждому":game.Game==Table.Hockey?"до 10 голов":"светлые начинают");
            string status=game.Game==Table.Checkers ? $"Светлые   {players[0]}        ·        Тёмные   {players[1]}" :
                $"{players[0]}    {game.Points[0]}    :    {game.Points[1]}    {players[1]}";
            matchStatus.text=status;
            if (game.Result>=0)
            {
                matchTitle.text=game.Result==2?"Ничья":game.Result==side?"Победа!":"Победил "+players[1-side];
                matchTip.text="Матч окончен     ·     Esc   Вернуться к экипажу";
                return;
            }
            if (!game.Playing)
            {
                matchStatus.text="Свободно второе место";
                matchTip.text="Напарник нажимает E у игры    ·    T   Играть с ИИ    ·    Esc   Выйти";
                if (input && keys.tKey.wasPressedThisFrame) club.Request((int)game.Game,ClubAction.Practice);
                return;
            }

            input&=mouse!=null;
            Ray ray=view.Camera.ScreenPointToRay(mouse==null?Vector2.zero:mouse.position.ReadValue());
            var plane=darts?new Plane(Vector3.back,ClubView.Target):
                new Plane(Vector3.up,game.Game==Table.Checkers?ClubView.Board:ClubView.Ice);
            if (!plane.Raycast(ray,out float distance)) return;
            var p=ray.GetPoint(distance);
            if (game.Game==Table.Hockey)
            {
                matchTip.text=(side==0?"Вы играете красной битой":"Вы играете синей битой")+"    ·    Двигайте мышью на своей половине    ·    Esc   Выйти";
                p-=ClubView.Ice;
                if (input) club.Request(0,ClubAction.Aim,new Vector2(p.x,p.z));
                return;
            }
            if (darts && Time.unscaledTime-lastThrow<1.1f)
                matchTitle.text=(game.Last==0?"Промах":"Попадание   +"+game.Last)+"     ·     "+game.Throws+" / 20";
            if (game.Turn!=side)
            {
                matchTip.text="Ход соперника     ·     Esc   Выйти";
                return;
            }
            if (!input) charging=false;
            if (darts)
            {
                if (game.Delay>0) { matchTip.text="Смена игрока    ·    Esc   Выйти";return; }
                int left=10-game.Throws/2;
                if (!dartReady)
                {
                    matchTip.text=$"Ваш бросок    ·    E   Взять дротик    ·    Осталось {left}    ·    Esc   Выйти";
                    if (input && keys.eKey.wasPressedThisFrame) dartReady=true;
                    return;
                }
                powerBar.gameObject.SetActive(true);
                matchTip.text="Мышь   прицел    ·    Зажмите ЛКМ и отпустите на метке    ·    Esc   Выйти";
                matchTitle.text=$"Дартс     /     Бросок   {11-left} из 10";
                if (input && mouse.leftButton.wasPressedThisFrame) { charging=true; chargeStart=Time.unscaledTime; }
                float force=charging?Mathf.PingPong((Time.unscaledTime-chargeStart)*.93f,1):0;
                powerFill.sizeDelta=new Vector2(412*force,12);
                if (charging && mouse.leftButton.wasReleasedThisFrame)
                {
                    p-=ClubView.Target;
                    club.Request(2,ClubAction.Throw,new Vector2(p.x,p.y),force);
                    dartReady=charging=false;
                }
                return;
            }
            var board=game.Board;
            matchTip.text=(board.Forced>=0?"Продолжайте взятие":board.Moves.Count>0 && board.Moves[0].take>=0?"Взятие обязательно":"Ваш ход")+
                "     ·     ЛКМ   Шашка и клетка     ·     Esc   Выйти";
            if (!input || !mouse.leftButton.wasPressedThisFrame) return;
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
