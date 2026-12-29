using LittlePlanet.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Events;

namespace LittlePlanet.PlanetSystem
{
    internal sealed partial class StationScene
    {
        private static readonly Color CoralScore=new Color32(255,107,75,255);
        private static readonly Color BlueScore=new Color32(70,203,255,255);
        private static readonly Color MatchInk=new Color32(11,26,48,249);
        private static readonly Color MatchGold=new Color32(255,199,91,255);
        private static readonly Color MatchDim=new Color32(169,197,215,255);
        private RectTransform modes,waiting,scorePanel,tipPanel,endPanel,medal,goalPanel;
        private TMP_Text modeGame,modeRule,modeNote,modePair,waitGame,waitPulse,scoreGame,scoreRule,goalText;
        private TMP_Text endTitle,endLine,endScore;
        private readonly TMP_Text[] scoreNames=new TMP_Text[2],scoreNumbers=new TMP_Text[2];
        private readonly Image[] teamBand=new Image[2],seatBars=new Image[2];
        private readonly RectTransform[] sparks=new RectTransform[34];
        private readonly Image[] fragments=new Image[34];
        private readonly int[] lastScore=new int[2];
        private readonly RectTransform[] awards=new RectTransform[3];
        private EclipseButton pairButton;
        private CanvasGroup resultFade,goalFade;
        private bool showingResult;
        private int lastGoal,endType;
        private float goalTime,endTime;

        private static string Rule(Table table) => table switch {
            Table.Hockey => $"До {ClubMatch.Goals} голов",
            Table.Checkers => "Светлые начинают",
            _ => $"По {ClubMatch.DartsPerPlayer} бросков"
        };
        private static Color Team(Table table,int i) => table==Table.Checkers
            ? (i==0?new Color32(255,235,199,255):new Color32(162,172,212,255))
            : (i==0?CoralScore:BlueScore);

        private TMP_Text MatchText(RectTransform parent,string value,float x,float y,float w,int size,Color tint,bool bold=false)
        {
            var t=Caption(parent,value,x,y,w,size,tint);
            t.overflowMode=TextOverflowModes.Truncate;
            t.enableAutoSizing=true;
            t.fontSizeMax=size;
            t.fontSizeMin=size*.72f;
            if (bold) t.fontStyle=FontStyles.Bold;
            return t;
        }
        private RectTransform MatchCard(RectTransform parent,string name,float x,float y,float w,float h,Color color,Vector2? anchor=null)
        {
            var rect=Box(parent,name,x,y,w,h,anchor);
            PanelFill(rect,color);
            return rect;
        }
        private RectTransform Curtain(string name,float opacity)
        {
            var bg=Box(matchUi,name,0,0,0,0);
            bg.anchorMin=Vector2.zero;
            bg.anchorMax=Vector2.one;
            Paint(bg,new Color(.008f,.029f,.069f,opacity),true);
            return bg;
        }
        private EclipseButton GameButton(RectTransform parent,string text,float x,float y,float width,Color tint,UnityAction onClick)
        {
            var r=Box(parent,text,x,y,width,54);
            var image=PanelFill(r,tint,true);
            var b=r.gameObject.AddComponent<EclipseButton>();
            b.targetGraphic=image;
            b.navigation=new Navigation {mode=Navigation.Mode.None};
            b.transition=Selectable.Transition.None;
            b.Hover=over=>{if(b.interactable) image.color=over ? Color.Lerp(tint,Color.white,.2f) : tint;};
            b.onClick.AddListener(onClick);
            MatchText(r,text,0,0,width-14,20,MatchInk,true);
            return b;
        }
        private void SetupMatchPanels()
        {
            var top=new Vector2(.5f,1);
            scorePanel=MatchCard(matchUi,"Scoreboard",0,-61,816,94,MatchInk,top);
            scoreGame=MatchText(scorePanel,"",0,13,228,25,Color.white,true);
            scoreRule=MatchText(scorePanel,"",0,-18,228,18,MatchGold,true);
            for (int i=0;i<2;i++)
            {
                int s=i*2-1;
                var badge=MatchCard(scorePanel,"Team",s*170,0,80,74,Team(Table.Hockey,i));
                teamBand[i]=badge.GetComponent<Image>();
                scoreNumbers[i]=MatchText(badge,"0",0,1,74,44,MatchInk,true);
                scoreNames[i]=MatchText(scorePanel,"",s*306,6,172,23,Color.white,true);
                seatBars[i]=PanelFill(Box(scorePanel,"Team light",s*306,-19,110,5),Team(Table.Hockey,i));
            }
            tipPanel=MatchCard(matchUi,"Match keys",0,41,922,52,MatchInk,new Vector2(.5f,0));
            matchTip=MatchText(tipPanel,"",0,1,895,19,Color.white);
            goalPanel=MatchCard(matchUi,"Goal",0,0,254,65,MatchInk);
            goalText=MatchText(goalPanel,"",0,0,236,32,MatchGold,true);
            goalFade=goalPanel.gameObject.AddComponent<CanvasGroup>();
            modes=Curtain("Choose opponent",.53f);
            var pane=MatchCard(modes,"Opponent",0,0,742,406,MatchInk);
            MatchText(pane,"И Г Р О В А Я     /     П А Л У Б А   0 2",0,163,530,15,MatchGold,true);
            modeGame=MatchText(pane,"",0,115,680,45,Color.white,true);
            modeRule=MatchText(pane,"",0,70,670,21,MatchDim);
            for(int i=0;i<2;i++)
            {
                var group=MatchCard(pane,"Mode",i==0?-174:174,-37,328,150,new Color32(29,53,79,255));
                Color accent=i==0?MatchGold:BlueScore;
                Symbol(group,i==0?EclipseGlyph.Shape.Rocket:EclipseGlyph.Shape.Crew,-113,35,35,35,accent);
                var detail=MatchText(group,i==0?"С бортовым ИИ":"С другом",30,36,216,21,Color.white,true);
                var b=GameButton(group,i==0?"1     Один игрок":"2     Два игрока",0,-30,286,accent,i==0?()=>PickMode(false):()=>PickMode(true));
                if(i==1){ pairButton=b; modePair=detail; }
            }
            modeNote=MatchText(pane,"",0,-153,700,17,MatchDim);
            waiting=Curtain("Waiting for crew",.46f);
            var lobby=MatchCard(waiting,"Waiting",0,0,658,355,MatchInk);
            waitGame=MatchText(lobby,"",0,131,614,22,MatchGold,true);
            MatchText(lobby,"Ждём второго игрока",0,81,618,36,Color.white,true);
            var seats=MatchCard(lobby,"Free seat",0,15,204,56,new Color32(29,55,81,255));
            Symbol(seats,EclipseGlyph.Shape.Crew,-56,0,39,39,BlueScore);
            waitPulse=MatchText(seats,"1 / 2",28,0,124,32,BlueScore,true);
            MatchText(lobby,"Друг подходит к игре и нажимает E",0,-40,610,21,Color.white);
            GameButton(lobby,"T     Играть с ИИ",0,-96,244,MatchGold,()=>{
                if (active!=null && active.Waiting && active.Seat(club.Me)==0)
                    club.Request((int)active.Game,ClubAction.Practice);
            });
            MatchText(lobby,"Esc    Выйти",0,-149,418,16,MatchDim);
            SetupMatchResult();
        }
        private void ResetMatchPanels()
        {
            foreach (var r in new[]{modes,waiting,scorePanel,tipPanel,endPanel,goalPanel,powerBar,dartSight})
                r.gameObject.SetActive(false);
            goalTime=-10;
        }
        private void ShowModes(ClubMatch game)
        {
            modes.gameObject.SetActive(true);
            modeGame.text=Tables[(int)game.Game];
            modeRule.text=Rule(game.Game);
            modePair.text=club.Solo?"Нужно лобби":"С другом";
            pairButton.interactable=!club.Solo;
            pairButton.targetGraphic.color=club.Solo?MatchDim:BlueScore;
            modeNote.text=club.Solo?"В меню выберите «Играть», затем «Только для друзей».     Esc   Назад":
                "Выберите соперника     ·     Esc   Назад";
        }
        private void AnimateWaiting()
        {
            waitPulse.color=Color.Lerp(BlueScore,Color.white,.35f+.32f*Mathf.Sin(Time.unscaledTime*4));
        }
        private void UpdateScores(ClubMatch game,int side,bool first)
        {
            string name=Tables[(int)game.Game];
            first|=waiting.gameObject.activeSelf;
            waiting.gameObject.SetActive(game.Waiting);
            scorePanel.gameObject.SetActive(!game.Waiting);
            tipPanel.gameObject.SetActive(game.Playing);
            if (game.Waiting)
            {
                waitGame.text=name+"    /    "+Rule(game.Game);
                return;
            }
            scoreGame.text=name;
            scoreRule.text=Rule(game.Game);
            for(int i=0;i<2;i++)
            {
                Color c=Team(game.Game,i);
                scoreNames[i].text=players[i];
                scoreNames[i].color=i==side ? c : Color.white;
                teamBand[i].color=seatBars[i].color=c;
                seatBars[i].rectTransform.sizeDelta=new Vector2(game.Game==Table.Hockey || i==game.Turn ? 122 : 42,5);
                int score=game.ScoreFor(i);
                scoreNumbers[i].text=score.ToString();
                scoreNumbers[i].rectTransform.localScale=Vector3.one;
                if (!first && game.Game==Table.Hockey && score>lastScore[i])
                {
                    goalTime=Time.unscaledTime;
                    lastGoal=i;
                    goalText.color=c;
                    goalText.text=watching?"ГОЛ!":side==i?"ВАШ ГОЛ!":"ГОЛ СОПЕРНИКА";
                }
                lastScore[i]=score;
            }
            if (game.Result>=0) PresentResult(game,side);
        }
        private void AnimateScores(ClubMatch game)
        {
            float t=(Time.unscaledTime-goalTime)/.8f;
            goalPanel.gameObject.SetActive(t<1);
            if (t<1)
            {
                goalFade.alpha=Mathf.Clamp01(5*(1-t));
                goalPanel.localScale=Vector3.one*(1+.19f*Mathf.Sin(Mathf.Min(1,t*2)*Mathf.PI));
                goalPanel.anchoredPosition=Vector2.up*(32*t);
                scoreNumbers[lastGoal].rectTransform.localScale=goalPanel.localScale;
            }
            else scoreNumbers[lastGoal].rectTransform.localScale=Vector3.one;
            if (game.Game==Table.Darts)
                scoreRule.text=Time.unscaledTime-lastThrow<1.1f ? (game.Last==0?"Промах":"Попадание    +"+game.Last):
                    $"Бросок  {game.Throws/2+1} / {ClubMatch.DartsPerPlayer}";
        }

        private void SetupMatchResult()
        {
            endPanel=Curtain("Full time",.56f);
            resultFade=endPanel.gameObject.AddComponent<CanvasGroup>();
            var card=MatchCard(endPanel,"Result",0,-12,558,358,new Color32(12,27,48,255));
            medal=Box(card,"Badge",0,139,150,150);
            for (int i=0;i<3;i++)
            {
                var glyph=awards[i]=Box(medal,"Award",0,0,150,150);
                var tint=i==0?MatchGold:i==1?BlueScore:MatchDim;
                MatchCard(glyph,"Emblem",0,0,103,103,MatchInk).localRotation=Quaternion.Euler(0,0,45);
                Symbol(glyph,EclipseGlyph.Shape.Glow,0,0,300,300,new Color(tint.r,tint.g,tint.b,.38f));
                Symbol(glyph,EclipseGlyph.Shape.Ring,0,0,114,114,tint);
                Symbol(glyph,EclipseGlyph.Shape.Ring,0,0,114,114,tint);
                glyph.GetChild(glyph.childCount-1).localRotation=Quaternion.Euler(0,0,180);
                float size=i==0?156:81;
                Symbol(glyph,i==0?EclipseGlyph.Shape.Star:i==1?EclipseGlyph.Shape.Rocket:EclipseGlyph.Shape.Eclipse,0,0,size,size,tint);
                foreach(int dir in new[]{-1,1})
                {
                    Symbol(glyph,EclipseGlyph.Shape.Glint,dir*106,7,32,32,tint);
                    Symbol(glyph,EclipseGlyph.Shape.Glint,dir*138,-12,15,15,tint);
                }
            }
            endTitle=MatchText(card,"",0,39,514,49,Color.white,true);
            endScore=MatchText(card,"",0,-21,508,41,Color.white,true);
            endLine=MatchText(card,"",0,-71,522,20,MatchDim);
            GameButton(card,"Esc    К экипажу",0,-129,334,MatchGold,ExitTable);
            for(int i=0;i<sparks.Length;i++)
            {
                bool star=i%5==0;
                var r=sparks[i]=Box(endPanel,"Streak",0,0,star?27:7,star?27:17);
                if (star) Symbol(r,EclipseGlyph.Shape.Glint,0,0,27,27,MatchGold);
                else fragments[i]=Paint(r,MatchGold);
            }
        }
        private void PresentResult(ClubMatch game,int side)
        {
            if (showingResult) return;
            showingResult=true;
            goalPanel.gameObject.SetActive(false);
            endPanel.gameObject.SetActive(true);
            endPanel.SetAsLastSibling();
            endTime=Time.unscaledTime;
            endType=game.Result==2?2:watching || game.Result==side ? 0 : 1;
            for (int i=0;i<3;i++) awards[i].gameObject.SetActive(i==endType);
            endTitle.text=endType==2?"Ничья":watching?"Победитель":endType==0?"Победа!":"Поражение";
            endTitle.color=endType==1?BlueScore:MatchGold;
            endScore.text=game.Game==Table.Checkers ? (game.Result==2?"Равная партия":game.Result==0?"Светлые":"Тёмные") :
                $"{lastScore[0]}   :   {lastScore[1]}";
            endLine.text=endType==2?"Силы равны. Ещё партию?":watching ? players[game.Result] :
                endType==1 ? "Соперник берёт раунд. Время для реванша!" :
                game.Game==Table.Hockey?"Решающий гол за вами!":"Партия за вами!";
            for (int i=0;i<sparks.Length;i++)
            {
                sparks[i].gameObject.SetActive(endType==0 || fragments[i]!=null);
                if (fragments[i]!=null) fragments[i].color=endType==1?BlueScore:
                    endType==2?MatchDim:i%3==1?CoralScore:i%3==2?BlueScore:MatchGold;
            }
        }
        private void AnimateResult()
        {
            float t=Mathf.Max(0,Time.unscaledTime-endTime);
            resultFade.alpha=Mathf.Clamp01(t*5);
            medal.localScale=Vector3.one*(1-Mathf.Exp(-6*t)*Mathf.Cos(11*t));
            medal.anchoredPosition=new Vector2(0,139+4*Mathf.Sin(t*3));
            medal.localRotation=Quaternion.Euler(0,0,endType==1?-22+10*Mathf.Sin(2*t):4*Mathf.Sin(3*t));
            for (int i=0;i<sparks.Length;i++)
            {
                var r=sparks[i];
                float start=i*.015f;
                float age=(t-start)/(1.2f+(i%7)*.13f);
                if (age<0 || age>=1) { r.localScale=Vector3.zero; continue; }
                float sign=i%2==0?-1:1;
                float k=(i*47%31)/30f;
                float x=sign*(295+(110+205*k)*age);
                float y=120+(210+320*(i*7%19)/18f)*age-995*age*age;
                if (endType==1)
                {
                    x=sign*(295+265*k-55*age);
                    y=406-915*age;
                }
                r.anchoredPosition=new Vector2(x,y);
                r.localScale=Vector3.one*Mathf.Sin(age*Mathf.PI);
                r.localRotation=Quaternion.Euler(0,0,endType==1?sign*14:i*35+sign*age*410);
            }
        }
    }
}
