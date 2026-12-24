using LittlePlanet.PlanetSystem;
using LittlePlanet.RuntimeInput;
using TMPro;
using UnityEngine;
using UnityEngine.Events;

namespace LittlePlanet.UI
{
    internal sealed partial class EclipseHud
    {
        private SurfaceSession surface;
        private EclipseGlyph reticle;
        private GameObject lobbyPanel, endScreen;
        private bool lobbyOpen;
        private TMP_Text crewStatus, countdown, roster, feedback;
        private TMP_Text readyCount, heldTool, resultNames, resultValues, totalScience, balance;
        private EclipseButton returnButton;
        private int lastVotes=-1, lastPlayers=-1;
        private float nextRefresh;
        private int displayedTime=-1;
        private Expedition run;

        private void MakeSurfaceHud()
        {
            surface=planet.GetComponent<SurfaceSession>();
            run=Expedition.Current;
            var steam=surface.Steam;
            crewStatus=Label(root,TopRight,-304,-74,470,22,"",TextAlignmentOptions.Right,3);
            countdown=Label(root,new(.5f,1),0,-74,430,27,"",TextAlignmentOptions.Center,4);
            reticle=Glyph(root,EclipseGlyph.Shape.Dot,0,0,34,34,Color.white);
            reticle.rectTransform.localScale=Vector3.one*1.35f;
            MakeScannerHud();
            heldTool=Label(root,new(0,0),282,84,440,22,"ГОРЕЛКА",TextAlignmentOptions.Left,4);
            Label(root,new(0,0),235,53,345,17,"WASD  движение     Пробел  прыжок",TextAlignmentOptions.Left,2).color=Halo;
            Label(root,new(0,0),257,29,389,17,"Shift  бег     Ctrl  присесть     C  камера",TextAlignmentOptions.Left,2).color=Halo;
            lobbyPanel=Panel("Экипаж",640);
            var panel=lobbyPanel.transform;
            roster=Label(panel,Middle,0,137,494,21,"");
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
            ActionButton(panel,"Настройки",0,-154,476,ToggleSettings);
            ActionButton(panel,"В главное меню",0,-214,476,run.Leave);
            lobbyPanel.SetActive(false);

            var shade=Rect(root,"Shift complete",Middle,0,0,0,0);
            shade.anchorMin=Vector2.zero;
            shade.anchorMax=Vector2.one;
            Draw<UnityEngine.UI.Image>(shade,new Color(.006f,.019f,.04f,.973f),true);
            Glyph(shade,EclipseGlyph.Shape.Rise,0,334,86,86,Halo);
            Label(shade,Middle,0,253,780,50,"Конец смены",TextAlignmentOptions.Center,4);
            Glyph(shade,EclipseGlyph.Shape.Horizon,0,193,750,8,Halo);
            resultNames=Label(shade,Middle,-100,66,396,24,"",TextAlignmentOptions.Left);
            resultValues=Label(shade,Middle,190,66,216,24,"",TextAlignmentOptions.Right);
            foreach (var column in new[]{resultNames,resultValues})
            {
                column.rectTransform.sizeDelta=new Vector2(column.rectTransform.sizeDelta.x,210);
                column.lineSpacing=56;
                column.color=Halo;
            }
            ScienceIcon(resultValues,2);
            ScienceIcon(resultValues,3);
            Glyph(shade,EclipseGlyph.Shape.Horizon,0,-54,750,8,Halo);
            totalScience=Label(shade,Middle,160,-110,276,34,"",TextAlignmentOptions.Right);
            totalScience.color=new Color(1,.79f,.50f);
            Label(shade,Middle,-98,-110,400,32,"Итого за смену",TextAlignmentOptions.Left).color=totalScience.color;
            ScienceIcon(totalScience);
            balance=Label(shade,Middle,160,-163,276,21,"",TextAlignmentOptions.Right);
            balance.color=Halo;
            Label(shade,Middle,-98,-163,400,21,"Общий баланс",TextAlignmentOptions.Left).color=Halo;
            ScienceIcon(balance);
            returnButton=ActionButton(shade,"Вернуться в хаб",0,-258,420,run.Link.ReturnToHub);
            readyCount=Label(shade,Middle,0,-331,540,23,"",TextAlignmentOptions.Center,2);
            readyCount.color=Halo;
            endScreen=shade.gameObject;
            endScreen.SetActive(false);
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
            if (run.Link.Target==Stage.End)
            {
                if (!endScreen.activeSelf)
                {
                    Close();
                    planet.MenuOpen=true;
                    reticle.enabled=false;
                    countdown.enabled=false;
                    var lab=run.Link.Lab;
                    planet.Currency.SetAmount(lab.Science);
                    resultNames.text=$"Растоплено льда\nПрирост биомассы\nБазовая награда\nБонус экипажа   +{lab.BonusPercent}%";
                    string ice=lab.Melted>0 && lab.Melted<.01f ? "<0,01" : lab.Melted.ToString("0.##").Replace('.',',');
                    string biomass=lab.Grown.ToString("0.##").Replace('.',',');
                    resultValues.text=$"{ice} м³\n{biomass} кг\n+{lab.BaseReward}\n+{lab.BonusReward}";
                    totalScience.text=$"+{lab.BaseReward+lab.BonusReward}";
                    balance.text=lab.Science.ToString();
                    endScreen.SetActive(true);
                    endScreen.transform.SetAsLastSibling();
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
            heldTool.text=!run.Link.Lab.HasLance ? "ГОРЕЛКА" :
                surface.UsingLance ? "2   ТЕРМОЛУЧ      ·      1   горелка" : "1   ГОРЕЛКА      ·      2   термолуч";
            if (seconds!=displayedTime)
            {
                displayedTime=seconds;
                countdown.text=$"СМЕНА  {run.Link.Shift:00}     {seconds/60:00}:{seconds%60:00}";
                countdown.color=seconds<=5 ? new Color(1,.72f,.41f) : Silver;
            }
            var steam=surface.Steam;
            reticle.enabled=!planet.MenuOpen;
            reticle.color=surface.Firing ? new Color(1,.64f,.18f) : surface.CanHeat ? Color.white : Muted;
            if (Time.unscaledTime<nextRefresh) return;
            nextRefresh=Time.unscaledTime+.25f;
            crewStatus.text=steam.HasLobby ? $"Экипаж   {surface.CrewSize} / {steam.MaxPlayers}     Esc" : "Esc    Меню";
            if (!lobbyOpen) return;
            string names=(steam.GetPersonaName(steam.LocalPeerId) ?? "Игрок")+"   ·   ты";
            foreach (var id in surface.Crew)
            {
                var ping=steam.PeerPingMilliseconds(id);
                names+="\n"+(steam.GetPersonaName(id) ?? "Игрок")+(ping.HasValue ? $"   ·   {ping} мс" : "");
            }
            roster.text=names;
        }
    }
}
