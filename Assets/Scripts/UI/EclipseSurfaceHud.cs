using LittlePlanet.PlanetSystem;
using LittlePlanet.RuntimeInput;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using Image=UnityEngine.UI.Image;

namespace LittlePlanet.UI
{
    internal sealed partial class EclipseHud
    {
        private SurfaceSession surface;
        private EclipseGlyph reticle;
        private GameObject lobbyPanel, endScreen;
        private bool lobbyOpen;
        private TMP_Text crewStatus, countdown, roster, feedback;
        private TMP_Text readyCount, personalIce, personalGrowth, shiftForecast;
        private int shownForecast=-1;
        private double shownIce=-1, shownGrowth=-1;
        private int landingCount=-1, landingTotal=-1, shownCrew=-1;
        private EclipseButton returnButton;
        private int lastVotes=-1, lastPlayers=-1;
        private float nextRefresh;
        private int displayedTime=-1;
        private Expedition run;

        internal void BeginShift()
        {
            if (endScreen==null) return; // First landing precedes the HUD's Start.
            Close();
            endScreen.SetActive(false);
            foreach (Transform child in endScreen.transform) Destroy(child.gameObject);
            lastVotes=lastPlayers=displayedTime=lastDecimetres=-1;
            shownIce=shownGrowth=-1;
            shownForecast=-1;
            landingCount=landingTotal=shownCrew=-1;
            surfaceHudWidth=0;
            nextRefresh=0;
            countdown.enabled=true;
            brushHint=null;
            waterTarget=null;
            if (scannerHint!=null)
            {
                Destroy(scannerHint.gameObject);
                Destroy(waterPin.gameObject);
                scannerHint=null;
            }
            MakeScannerHud();
        }

        private void MakeSurfaceHud()
        {
            surface=planet.GetComponent<SurfaceSession>();
            run=Expedition.Current;
            var steam=surface.Steam;
            crewStatus=Label(root,TopRight,-304,-74,470,22,"",TextAlignmentOptions.Right,3);
            countdown=Label(root,new(.5f,1),0,-74,830,27,"",TextAlignmentOptions.Center,4);
            MakeScannerHud();
            MakeToolBar();
            // The two personal counters and shared estimate sit on a single
            // line below the clock. Hide the strip with the rest of the field UI.
            var work=Rect(toolOverlay,"Shift progress",TopLeft,493,-121,904,40);
            Draw<Image>(work,new Color(.022f,.068f,.11f,.81f));
            var divider=new Color(.57f,.8f,1,.35f);
            Draw<Image>(Rect(work,"Divider",Middle,-182,0,2,20),divider);
            Draw<Image>(Rect(work,"Divider",Middle,88,0,2,20),divider);
            personalIce=Label(work,Middle,-317,0,244,19,"");
            personalIce.color=Color.white;
            personalGrowth=Label(work,Middle,-47,0,244,19,"");
            personalGrowth.color=new Color(.56f,.93f,.75f);
            shiftForecast=Label(work,Middle,283,0,310,19,"");
            shiftForecast.color=new Color(1,.83f,.55f);
            ScienceIcon(shiftForecast);
            foreach (var text in new[]{personalIce,personalGrowth,shiftForecast})
            {
                text.enableAutoSizing=true;
                text.fontSizeMin=14;
                text.fontSizeMax=19;
            }
            lobbyPanel=Panel("Экипаж",640);
            var panel=lobbyPanel.transform;
            roster=Label(panel,Middle,0,140,494,16,"");
            roster.rectTransform.sizeDelta=new Vector2(494,172);
            roster.overflowMode=TextOverflowModes.Ellipsis;
            roster.richText=false;
            feedback=Label(panel,Middle,0,34,500,17,"");
            if (steam.HasLobby)
            {
                if (steam.IsHost)
                    ActionButton(panel,"Пригласить",-122,-18,232,()=>{
                        if (steam.OverlayAvailable) steam.Invite();
                        else feedback.text="Оверлей недоступен. Скопируй код лобби.";
                    });
                ActionButton(panel,"Скопировать код",steam.IsHost ? 122 : 0,-18,232,()=>{
                    GUIUtility.systemCopyBuffer=steam.LobbyId.ToString();
                    feedback.text="Код лобби скопирован";
                });
            }
            ActionButton(panel,"Продолжить",0,-94,476,Close);
            ActionButton(panel,"Настройки",-122,-154,232,ToggleSettings);
            ActionButton(panel,"Завести баг",122,-154,232,()=>BugReportWindow.Show(root,font));
            ActionButton(panel,"В главное меню",0,-214,476,run.Leave);
            Label(panel,Middle,0,-270,520,16,run.Link.Leader
                ? "При выходе текущая смена не сохранится" : "Мир сохраняется у хоста");
            lobbyPanel.SetActive(false);

            var shade=Rect(root,"Shift complete",Middle,0,0,0,0);
            shade.anchorMin=Vector2.zero;
            shade.anchorMax=Vector2.one;
            Draw<UnityEngine.UI.Image>(shade,new Color(.006f,.019f,.04f,.973f),true);
            endScreen=shade.gameObject;
            endScreen.SetActive(false);
        }

        static string IceAmount(double volume) =>
            (volume>0 && volume<.01 ? "<0,01" : volume.ToString("0.##").Replace('.',','))+" м³";

        static string GrowthAmount(double kg) =>
            (kg>0 && kg<.01 ? "<0,01" : kg.ToString("0.##").Replace('.',','))+" кг";

        void MakeResults()
        {
            var link=run.Link;
            var lab=link.Lab;
            var rows=link.Stats.Rows;
            var shade=endScreen.transform;
            int count=Mathf.Min(8,rows.Count);
            float top=303+20*(count-1);
            Glyph(shade,EclipseGlyph.Shape.Rise,0,top,70,70,Halo);
            Label(shade,Middle,0,top-66,800,46,"Конец смены",TextAlignmentOptions.Center,4);
            Glyph(shade,EclipseGlyph.Shape.Horizon,0,top-112,840,8,Halo);
            TMP_Text Left(float y,string text,float size=21) =>
                Label(shade,Middle,-258,y,274,size,text,TextAlignmentOptions.Left);
            TMP_Text Right(float y,string text,float size=21) =>
                Label(shade,Middle,318,y,154,size,text,TextAlignmentOptions.Right);
            TMP_Text Number(float x,float y,string text,float size=21)
            {
                var label=Label(shade,Middle,x,y,152,size,text,TextAlignmentOptions.Right);
                label.enableAutoSizing=true;
                label.fontSizeMin=15;
                label.fontSizeMax=size;
                return label;
            }
            float header=top-150;
            Left(header,"Экипаж",18).color=Halo;
            Number(-31,header,"Растоплено",18).color=Halo;
            Number(132,header,"Выращено",18).color=Halo;
            Right(header,"Заработано",18).color=Halo;
            var names=new TMP_Text[count];
            var melted=new TMP_Text[count];
            var grown=new TMP_Text[count];
            var earned=new TMP_Text[count];
            for (int i=0;i<count;i++)
            {
                float y=top-195-i*40;
                names[i]=Left(y,"");
                names[i].richText=false;
                names[i].overflowMode=TextOverflowModes.Ellipsis;
                melted[i]=Number(-31,y,"");
                grown[i]=Number(132,y,"");
                earned[i]=Right(y,"");
            }
            int offset=0;
            void Fill()
            {
                for (int i=0;i<count;i++)
                {
                    bool active=i+offset<rows.Count;
                    names[i].gameObject.SetActive(active);
                    melted[i].gameObject.SetActive(active);
                    grown[i].gameObject.SetActive(active);
                    earned[i].gameObject.SetActive(active);
                    if (!active) continue;
                    var item=rows[i+offset];
                    bool mine=item.Id==link.LocalPeerId;
                    string person=surface.Steam.GetPersonaName(item.Id) ?? (mine ? "Ты" : $"Игрок {i+offset+1}");
                    names[i].text=(mine && person!="Ты" ? "Ты   ·   " : "")+person.Replace('\n',' ').Replace('\r',' ');
                    names[i].color=melted[i].color=grown[i].color=mine ? new Color(1,.79f,.50f) : Color.white;
                    melted[i].text=IceAmount(item.Ice);
                    grown[i].text=GrowthAmount(item.Grown);
                    earned[i].text="+"+item.Earned;
                }
            }
            Fill();
            foreach (var number in earned) ScienceIcon(number);
            // More than eight contributors are possible if a seat changed hands.
            if (rows.Count>count)
            {
                int pages=(rows.Count+count-1)/count;
                foreach(int dir in new[]{-1,1})
                    ActionButton(shade,dir<0 ? "<" : ">",456*dir,top-327,52,()=>{
                        offset=((offset/count+dir+pages)%pages)*count;
                        Fill();
                    });
            }
            float line=top-227-(count-1)*40;
            Glyph(shade,EclipseGlyph.Shape.Horizon,0,line,840,8,Halo);
            // The figures above are individual shares of the payout. This
            // breakdown uses the crew totals before applying its bonus once.
            void Source(float x,EclipseGlyph.Shape symbol,Color tint,string title,string quantity,int science)
            {
                var mark=Glyph(shade,symbol,x+19,line-44,64,64,tint);
                mark.rectTransform.localScale=Vector3.one*.63f;
                Label(shade,Middle,x+134,line-30,162,18,title,TextAlignmentOptions.Left).color=tint;
                var volume=Label(shade,Middle,x+134,line-58,162,21,quantity,TextAlignmentOptions.Left);
                volume.enableAutoSizing=true;
                volume.fontSizeMin=15;
                volume.fontSizeMax=21;
                var points=Number(x+295,line-44,"+"+science,23);
                points.color=tint;
                ScienceIcon(points);
            }
            Source(-395,EclipseGlyph.Shape.Snowflake,Halo,"Плавка льда",IceAmount(lab.Melted),
                CrewResearch.IceScience(lab.Melted));
            Source(24,EclipseGlyph.Shape.Seedling,new Color(.56f,.93f,.75f),"Озеленение",GrowthAmount(lab.Grown),
                CrewResearch.GrowthScience(lab.Grown));
            Draw<Image>(Rect(shade,"Divider",Middle,0,line-44,1,51),new Color(.57f,.8f,1,.35f));
            line-=28;
            Label(shade,Middle,-293,line-73,204,19,"Базовая награда",TextAlignmentOptions.Left).color=Halo;
            var basic=Number(-100,line-73,"+"+lab.BaseReward,19);
            basic.color=Halo;
            ScienceIcon(basic);
            Label(shade,Middle,136,line-73,224,19,$"Бонус экипажа   +{lab.BonusPercent}%",TextAlignmentOptions.Left).color=Halo;
            var bonus=Right(line-73,"+"+lab.BonusReward,19);
            bonus.color=Halo;
            ScienceIcon(bonus);
            var gold=new Color(1,.79f,.50f);
            Left(line-126,"Общий доход",31).color=gold;
            var income=Right(line-126,"+"+(lab.BaseReward+lab.BonusReward),31);
            income.color=gold;
            ScienceIcon(income);
            Left(line-171,"Общий баланс").color=Halo;
            var balance=Right(line-171,lab.Science.ToString());
            balance.color=Halo;
            ScienceIcon(balance);
            Label(shade,Middle,0,line-210,780,17,link.Leader ? run.SaveMessage : "Мир сохраняется у хоста").color=Halo;
            returnButton=ActionButton(shade,"Вернуться в хаб",0,line-263,420,link.ReturnToHub);
            string goal=null;
            if (!lab.HasDuo)
            {
                var tool=FieldGuide.NextTool(lab);
                goal=FieldGuide.Name(tool)+"   ·   "+FieldGuide.Need(lab,tool,planet.BiomassKg);
            }
            else if (!lab.HasScanner && PlanetLayout.Active.HasWater)
                goal="Сканер воды   ·   "+FieldGuide.ScanGoal(lab,planet.Ice.Volume.GlobalMeltFraction);
            if (goal!=null)
            {
                var next=Label(shade,Middle,0,line-324,856,22,goal);
                next.color=gold;
                next.enableAutoSizing=true;
                next.fontSizeMin=16;
                next.fontSizeMax=22;
            }
            readyCount=Label(shade,Middle,0,line-(goal==null ? 321 : 365),540,23,"",TextAlignmentOptions.Center,2);
            readyCount.color=Halo;
        }

        private EclipseButton ActionButton(Transform parent,string caption,float x,float y,float width,UnityAction action)
        {
            var r=Rect(parent,caption,Middle,x,y,width,52);
            var button=ButtonAt(r,action);
            button.targetGraphic.color=new Color(.40f,.60f,.76f,.22f);
            button.Hover=over=>button.targetGraphic.color=new Color(.40f,.60f,.76f,over ? .46f : .22f);
            Label(r,Middle,0,0,width-18,21,caption);
            return button;
        }

        private void SurfaceKeys()
        {
            if (InFlight)
            {
                if (!LandingAllowed || surface.Steam.OverlayActive ||
                    !InputCompat.WasKeyPressedThisFrame(KeyCode.Escape)) return;
                CloseFlight();
            }
            if (BugReportWindow.Current!=null)
            {
                if (!surface.Steam.OverlayActive && InputCompat.WasKeyPressedThisFrame(KeyCode.Escape))
                    BugReportWindow.Current.Close();
                return;
            }
            if (!surface.Steam.OverlayActive && run.Link.Target==Stage.End && InputCompat.WasKeyPressedThisFrame(KeyCode.Escape))
                BugReportWindow.Show(root,font);
            if (surface.Steam.OverlayActive || run.Link.Target!=Stage.Planet) return;
            if (InputCompat.WasKeyPressedThisFrame(KeyCode.Tab)) ToggleSettings();
            if (scannerHint!=null && Application.isFocused && !planet.MenuOpen && surface.Ready &&
                InputCompat.WasKeyPressedThisFrame(KeyCode.T)) ScanWater();
            if (!InputCompat.WasKeyPressedThisFrame(KeyCode.Escape)) return;
            if (planet.MenuOpen) Close();
            else
            {
                lobbyOpen=true;
                ShowMenu();
            }
        }

        private void UpdateSurfaceHud()
        {
            UpdateScannerHud();
            UpdateToolBar();
            if (run.Link.Target==Stage.End)
            {
                if (!endScreen.activeSelf)
                {
                    Close();
                    planet.MenuOpen=true;
                    countdown.enabled=false;
                    var lab=run.Link.Lab;
                    planet.Currency.SetAmount(lab.Science);
                    MakeResults();
                    endScreen.SetActive(true);
                    endScreen.transform.SetAsLastSibling();
                    if (BugReportWindow.Current!=null) BugReportWindow.Current.transform.SetAsLastSibling();
                    Cursor.lockState=CursorLockMode.None;
                    Cursor.visible=true;
                }
                var link=run.Link;
                if (link.ReturnRequested && returnButton.interactable)
                {
                    returnButton.interactable=false;
                    returnButton.Hover=null;
                    returnButton.targetGraphic.color=new Color(.40f,.60f,.76f,.14f);
                    returnButton.GetComponentInChildren<TMP_Text>().text="Ждём экипаж";
                }
                if (lastVotes!=link.ReturnCount || lastPlayers!=link.PlayerCount)
                {
                    lastVotes=link.ReturnCount;
                    lastPlayers=link.PlayerCount;
                    readyCount.text=lastPlayers>1 && lastVotes>0 ? $"{lastVotes}/{lastPlayers} готовы" : "";
                }
                return;
            }
            int seconds=Mathf.CeilToInt(run.Link.Remaining);
            if (!surface.Ready)
            {
                displayedTime=-1;
                int ready=run.Link.Running ? -2 : run.Link.LandingCount;
                if (ready!=landingCount || landingTotal!=run.Link.PlayerCount)
                {
                    landingCount=ready;
                    landingTotal=run.Link.PlayerCount;
                    countdown.color=Silver;
                    countdown.text=run.Link.Running ? "Синхронизация планеты…" :
                        $"Высадка   ·   Готовы {ready}/{landingTotal}";
                }
            }
            else if (seconds!=displayedTime)
            {
                displayedTime=seconds;
                landingCount=-1;
                countdown.text=$"СМЕНА  {run.Link.Shift:00}     {seconds/60:00}:{seconds%60:00}";
                countdown.color=seconds<=5 ? new Color(1,.72f,.41f) : Silver;
            }
            var steam=surface.Steam;
            if (Time.unscaledTime<nextRefresh) return;
            nextRefresh=Time.unscaledTime+.25f;
            double personal=run.Link.Stats.Melted(run.Link.LocalPeerId);
            double biomass=run.Link.Stats.Grown(run.Link.LocalPeerId);
            if (personal!=shownIce)
            {
                shownIce=personal;
                personalIce.text="Растоплено тобой   "+IceAmount(personal);
            }
            if (biomass!=shownGrowth)
            {
                shownGrowth=biomass;
                personalGrowth.text="Выращено тобой   "+GrowthAmount(biomass);
            }
            int forecast=run.Link.Stats.ExpectedScience(run.Link.Lab);
            if (forecast!=shownForecast)
            {
                shownForecast=forecast;
                shiftForecast.text="Прогноз экипажа с бонусом   +"+forecast;
            }
            int size=steam.HasLobby ? surface.CrewSize : 0;
            if (size!=shownCrew)
            {
                shownCrew=size;
                crewStatus.text=steam.HasLobby ? $"Экипаж   {size} / {steam.MaxPlayers}     Esc" : "Esc    Меню";
            }
            if (!lobbyOpen) return;
            string Name(ulong id)
            {
                var name=(steam.GetPersonaName(id) ?? "Игрок").Replace('\n',' ').Replace('\r',' ');
                return name.Length>23 ? name.Substring(0,22)+"…" : name;
            }
            string names=Name(steam.LocalPeerId)+"   ·   ты";
            foreach (var id in surface.Crew)
            {
                var ping=steam.PeerPingMilliseconds(id);
                names+="\n"+Name(id)+(ping.HasValue ? $"   ·   {ping} мс" : "");
            }
            roster.text=names;
        }
    }
}
