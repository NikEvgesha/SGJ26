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
        internal static readonly Color ResultsBackdrop=new(.006f,.019f,.04f,1f);
        private SurfaceSession surface;
        private EclipseGlyph reticle;
        private GameObject lobbyPanel, endScreen;
        private bool lobbyOpen;
        private CrewMarkers crewMarkers;
        private TMP_Text crewStatus, countdown, roster, feedback;
        private RectTransform clockPanel;
        private TMP_Text readyCount, personalIce, personalGrowth, shiftForecast;
        private TMP_Text trialDistance, trialCourse, routeText;
        private RectTransform routeBar;
        private RectTransform droneBar;
        private TMP_Text droneText;
        private (int ice,int growth) shownDroneWork=(-1,-1);
        private (int site,int course,int count,int total,bool near,bool low,bool used,bool beacon,string biome,bool transfer) lastRoute;
        private int trialDecimetres=-1;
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
            lastVotes=lastPlayers=displayedTime=-1;
            shownIce=shownGrowth=-1;
            shownForecast=-1;
            trialDecimetres=-1;
            lastRoute.site=-1;
            shownDroneWork=(-1,-1);
            droneBar.gameObject.SetActive(false);
            landingCount=landingTotal=shownCrew=-1;
            surfaceHudWidth=0;
            nextRefresh=0;
            clockPanel.gameObject.SetActive(true);
            brushHint=null;
            MakeScannerHud();
        }

        private void MakeSurfaceHud()
        {
            surface=planet.GetComponent<SurfaceSession>();
            run=Expedition.Current;
            var steam=surface.Steam;
            crewMarkers=new CrewMarkers(root,font,steam);
            crewStatus=Label(root,TopRight,-304,-74,470,22,"",TextAlignmentOptions.Right,3);
            // A short, dark backing keeps the clock legible against sunlit ice.
            // Only the longer landing messages need the wider panel.
            var contrast=new Color(.015f,.057f,.091f,.94f);
            clockPanel=Rect(root,"Shift clock",new(.5f,1),0,-64,352,50);
            Draw<Image>(clockPanel,contrast);
            countdown=Label(clockPanel,Middle,0,0,316,28,"",TextAlignmentOptions.Center,3);
            countdown.fontStyle=FontStyles.Bold;
            countdown.enableAutoSizing=true;
            countdown.fontSizeMin=20;
            countdown.fontSizeMax=28;
            MakeScannerHud();
            MakeToolBar();
            // The two personal counters and shared estimate sit on a single
            // line below the clock. Hide the strip with the rest of the field UI.
            var work=Rect(toolOverlay,"Shift progress",TopLeft,493,-121,904,40);
            Draw<Image>(work,contrast);
            var divider=new Color(.57f,.8f,1,.48f);
            Draw<Image>(Rect(work,"Divider",Middle,-182,0,2,20),divider);
            Draw<Image>(Rect(work,"Divider",Middle,88,0,2,20),divider);
            personalIce=Label(work,Middle,-317,0,244,19,"");
            personalIce.color=Color.white;
            personalGrowth=Label(work,Middle,-47,0,244,19,"");
            personalGrowth.color=new Color(.65f,1,.8f);
            shiftForecast=Label(work,Middle,283,0,310,19,"");
            shiftForecast.color=new Color(1,.87f,.62f);
            ScienceIcon(shiftForecast);
            foreach (var text in new[]{personalIce,personalGrowth,shiftForecast})
            {
                text.enableAutoSizing=true;
                text.fontSizeMin=14;
                text.fontSizeMax=19;
            }
            routeBar=Rect(toolOverlay,"Surface navigation",TopLeft,416,-170,750,40);
            Draw<Image>(routeBar,contrast);
            routeText=Label(routeBar,Middle,0,0,718,19,"",TextAlignmentOptions.Left);
            routeText.color=new Color(1,.84f,.54f);
            routeText.enableAutoSizing=true;
            routeText.fontSizeMin=15;
            routeText.fontSizeMax=19;
            routeBar.gameObject.SetActive(false);
            droneBar=Rect(toolOverlay,"Drone shift bonus",TopLeft,383,-219,684,40);
            Draw<Image>(droneBar,contrast);
            droneText=Label(droneBar,Middle,0,0,652,19,"",TextAlignmentOptions.Left);
            droneText.enableAutoSizing=true;
            droneText.fontSizeMin=15;
            droneText.fontSizeMax=19;
            droneBar.gameObject.SetActive(false);
            lastRoute.site=-1;
            if (PlanetLayout.Active.IsTrial)
            {
                var trial=Rect(toolOverlay,"Radius trial",TopRight,-251,-134,420,66);
                Draw<Image>(trial,contrast);
                trialCourse=Label(trial,Middle,0,-13,396,17,"");
                trialCourse.color=new Color(.65f,1,.8f);
                trialDistance=Label(trial,Middle,0,13,396,19,"");
                trialDistance.color=Halo;
                trialDistance.enableAutoSizing=true;
                trialDistance.fontSizeMin=15;
                trialDistance.fontSizeMax=19;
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
            Draw<UnityEngine.UI.Image>(shade,ResultsBackdrop,true);
            endScreen=shade.gameObject;
            endScreen.SetActive(false);
        }

        static string IceAmount(double volume) =>
            (volume>0 && volume<.01 ? "<0,01" : volume.ToString("0.##").Replace('.',','))+" м³";

        static string GrowthAmount(double kg) =>
            (kg>0 && kg<.01 ? "<0,01" : kg.ToString("0.##").Replace('.',','))+" кг";

        static string TrialReadout(int dm) =>
            $"Радиус {PlanetLayout.Radius:0} м   ·   Твой путь {dm/10},{dm%10} м";

        void MakeResults()
        {
            var link=run.Link;
            var lab=link.Lab;
            var progress=link.Progress;
            var leaf=new Color(.64f,1,.75f);
            var rows=link.Stats.Rows;
            var shade=endScreen.transform;
            int count=Mathf.Min(8,rows.Count);
            float top=303+20*(count-1);
            if (trialDistance!=null)
                Label(shade,Middle,0,top+55,900,22,TrialReadout(Mathf.RoundToInt(surface.TrialMetres*10))+
                    (surface.TrialArrival<0 ? "" : $"    ·    Низина за {surface.TrialArrival:0.0} с")).color=Halo;
            Glyph(shade,progress.Complete ? EclipseGlyph.Shape.Seedling : EclipseGlyph.Shape.Rise,
                0,top,70,70,progress.Complete ? leaf : Halo);
            Label(shade,Middle,0,top-66,800,46,progress.Complete ? "Планета восстановлена!" :
                "Конец смены",TextAlignmentOptions.Center,4).color=progress.Complete ? leaf : Color.white;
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
            // Drone work is paid once, separately from the player shares.
            // It stays visible on every page of the crew list.
            if (progress.AutoScience>0 || lab.Level(Research.ThermalFleet)>0 && !progress.Complete)
            {
                float y=line-9;
                string fleet=ClimatePlan.Active(link) ? $"Дроны   ·   +{ClimatePlan.ManualBoost} % мощности" : "Дроны";
                Left(y,fleet,19).color=leaf;
                Number(-31,y,IceAmount(progress.AutoIce)).color=leaf;
                Number(132,y,GrowthAmount(progress.AutoGrowth)).color=leaf;
                var automatic=Right(y,"+"+progress.AutoScience);
                automatic.color=leaf;
                ScienceIcon(automatic);
                line-=40;
            }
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
                lab.IceReward(lab.Melted));
            Source(24,EclipseGlyph.Shape.Seedling,new Color(.56f,.93f,.75f),"Озеленение",GrowthAmount(lab.Grown),
                lab.GreenReward(lab.Grown));
            Draw<Image>(Rect(shade,"Divider",Middle,0,line-44,1,51),new Color(.57f,.8f,1,.35f));
            line-=28;
            Label(shade,Middle,-293,line-73,204,19,"Доход корабля",TextAlignmentOptions.Left).color=Halo;
            var basic=Number(-100,line-73,"+"+lab.ShipReward,19);
            basic.color=Halo;
            ScienceIcon(basic);
            Label(shade,Middle,136,line-73,224,19,$"Бонус экипажа   +{lab.BonusPercent}%",TextAlignmentOptions.Left).color=Halo;
            var bonus=Right(line-73,"+"+lab.BonusReward,19);
            bonus.color=Halo;
            ScienceIcon(bonus);
            var gold=new Color(1,.79f,.50f);
            Left(line-126,"Общий доход",31).color=gold;
            var income=Right(line-126,"+"+(lab.BaseReward+lab.BonusReward+progress.AutoScience),31);
            income.color=gold;
            ScienceIcon(income);
            Left(line-171,"Общий баланс").color=Halo;
            var balance=Right(line-171,lab.Science.ToString());
            balance.color=Halo;
            ScienceIcon(balance);
            Label(shade,Middle,0,line-210,780,17,link.Leader ? run.SaveMessage : "Мир сохраняется у хоста").color=Halo;
            returnButton=ActionButton(shade,"Вернуться в хаб",0,line-263,420,link.ReturnToHub);
            string goal=null;
            if (progress.Complete)
                goal="Весь лёд растаял   ·   Вся суша озеленена";
            else if (!lab.HasDuo)
            {
                var tool=FieldGuide.NextTool(lab);
                goal=FieldGuide.Name(tool)+"   ·   "+FieldGuide.Need(lab,tool,link.Progress.BiomassKg);
            }
            else if (!lab.HasScanner && PlanetLayout.Active.HasWater)
                goal="Сканер воды   ·   "+FieldGuide.ScanGoal(lab,link.Progress.Melted);
            else if (lab.Level(Research.ThermalFleet)>0)
                goal="Растоплено льда   "+StationScene.ClimatePercent(progress.Melted)+
                    "       ·       Озеленено суши   "+StationScene.ClimatePercent(progress.Green);
            else if (progress.Melted>=IceOcean.UnlockFraction)
                goal="Климат   ·   Тепловые дроны в мастерской   ·   "+lab.Price(Research.ThermalFleet)+" науки";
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

        private void UpdateCourse()
        {
            var link=run.Link;
            bool show=surface.Ready;
            if (routeBar.gameObject.activeSelf!=show) routeBar.gameObject.SetActive(show);
            if (!show) return;
            bool transfer=link.Lab.Level(Research.Transfer)>0;
            string biome=SurfaceBiome.Name(surface.Feet);
            bool near=transfer && surface.NearPad, low=link.Remaining<=ExpeditionLink.TransferSeconds+1;
            int count=link.Course<0 || !link.Leader ? 0 : surface.Gathered();
            var state=(link.LandingIndex,link.Course,count,link.PlayerCount,near,low,link.Transferred,surface.PadRequested,biome,transfer);
            if (state==lastRoute) return;
            lastRoute=state;
            float width=transfer ? (trialDistance==null ? 904 : 750) : 410;
            routeBar.anchoredPosition=new Vector2(41+width*.5f,-170);
            routeBar.sizeDelta=new Vector2(width,40);
            routeText.rectTransform.sizeDelta=new Vector2(width-32,32);
            string location=link.Sites.Name(link.LandingIndex)+"   ·   "+biome;
            if (!transfer)
            {
                routeText.text=location;
                return;
            }
            string action=link.Transferred ? "Перелёт использован" : low ? "Мало времени для перелёта" :
                link.Course<0 ? (link.Leader && near ? "F   Выбрать зону для перелёта" :
                near ? "Маршрут выбирает хост у челнока" :
                surface.PadRequested ? "F   Скрыть маяк челнока" : "F   Показать путь к челноку") :
                !link.Leader ? (near ? "Ждём старта" : "Вернитесь к челноку") :
                count<link.PlayerCount ? $"У челнока   {count}/{link.PlayerCount}    ·    F   Сменить курс" :
                "E   Перелёт за 2 с    ·    F   Сменить курс";
            string route=link.Course<0 ? location :
                link.Sites.Name(link.LandingIndex)+"   >   "+link.Sites.Name(link.Course);
            routeText.text=route+"     /     "+action;
        }

        private void UpdateDroneWork()
        {
            var link=run.Link;
            bool show=surface.Ready && !link.Progress.Complete && link.Lab.Level(Research.ThermalFleet)>0;
            if (droneBar.gameObject.activeSelf!=show) droneBar.gameObject.SetActive(show);
            if (!show) return;
            // During a shift the host sends each contributor's work, including
            // previous crew members who left before the settlement.
            double ice=0,growth=0;
            foreach (var row in link.Stats.Rows) { ice+=row.Ice; growth+=row.Grown; }
            int heat=Mathf.FloorToInt((float)ice),seeds=Mathf.FloorToInt((float)growth);
            bool active=heat>=ClimatePlan.ManualIce || seeds>=ClimatePlan.ManualGrowth;
            var work=active ? (ClimatePlan.ManualIce,ClimatePlan.ManualGrowth) : (heat,seeds);
            if (shownDroneWork==work) return;
            shownDroneWork=work;
            droneText.color=active ? new Color(.65f,1,.8f) : Halo;
            droneText.text=active ? $"Экипаж усилил дроны на {ClimatePlan.ManualBoost} % до конца смены" :
                $"Дроны +{ClimatePlan.ManualBoost} %   ·   Вместе   {heat} / {ClimatePlan.ManualIce} м³ льда   или   {seeds} / {ClimatePlan.ManualGrowth} кг растений";
        }

        private void UpdateSurfaceHud()
        {
            UpdateScannerHud();
            // On a narrow canvas the progress strip occupies the entire first row.
            if (trialDistance!=null && root.rect.width!=surfaceHudWidth)
                ((RectTransform)trialDistance.transform.parent).anchoredPosition=
                    new Vector2(-251,root.rect.width<1420 ? -181 : -134);
            UpdateToolBar();
            UpdateFirstIce();
            if (run.Link.Target==Stage.End)
            {
                if (!endScreen.activeSelf)
                {
                    Close();
                    planet.MenuOpen=true;
                    clockPanel.gameObject.SetActive(false);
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
                    clockPanel.sizeDelta=new Vector2(508,50);
                    countdown.rectTransform.sizeDelta=new Vector2(472,45);
                    countdown.color=Silver;
                    countdown.text=run.Link.Running ? "Синхронизация планеты…" :
                        $"Высадка   ·   Готовы {ready}/{landingTotal}";
                }
            }
            else if (seconds!=displayedTime)
            {
                if (displayedTime<0)
                {
                    clockPanel.sizeDelta=new Vector2(352,50);
                    countdown.rectTransform.sizeDelta=new Vector2(316,45);
                }
                displayedTime=seconds;
                landingCount=-1;
                countdown.text=$"СМЕНА  {run.Link.Shift:00}     {seconds/60:00}:{seconds%60:00}";
                countdown.color=seconds<=5 ? new Color(1,.74f,.42f) : Color.white;
            }
            UpdateCourse();
            var steam=surface.Steam;
            if (Time.unscaledTime<nextRefresh) return;
            nextRefresh=Time.unscaledTime+.25f;
            UpdateDroneWork();
            if (trialDistance!=null)
            {
                int dm=Mathf.RoundToInt(surface.TrialMetres*10);
                if (dm!=trialDecimetres)
                {
                    trialDecimetres=dm;
                    trialDistance.text=TrialReadout(dm);
                    trialCourse.text=surface.TrialArrival>=0 ? $"У низины за {surface.TrialArrival:0.0} с" :
                        surface.TrialRemaining<0 ? "В поясе нет низин" :
                        $"G   Повернуться к низине   ·   ≈ {surface.TrialRemaining:0} м";
                }
            }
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
