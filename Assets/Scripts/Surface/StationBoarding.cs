using LittlePlanet.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LittlePlanet.PlanetSystem
{
    internal sealed partial class StationScene
    {
        private RectTransform footHud, boarding;
        private TMP_Text seats, boardingStatus, launchLabel;
        private Button launch;
        private int lastSeats=-1, lastTotal=-1;

        private void BoardingPanel()
        {
            float half=link.Leader ? 340 : 225;
            boarding=Box(canvas,"Shuttle",0,100,half*2,106,new Vector2(.5f,0));
            Paint(boarding,Ink,true);
            Symbol(boarding,EclipseGlyph.Shape.Horizon,0,53,half*2,6,Ice);
            seats=Caption(boarding,"",148-half,14,240,23,Color.white,TextAlignmentOptions.Left);
            boardingStatus=Caption(boarding,"",148-half,-16,240,16,Ice,TextAlignmentOptions.Left);
            Choice("E    Выйти",347-half,0,150,()=>{ if (link.Aboard) ToggleBoarding(); },parent:boarding);
            if (link.Leader)
            {
                launchLabel=Choice("Начать смену",208,0,214,()=>{
                    if (page==null && !run.Loading && !steam.OverlayActive && link.CanLaunch)
                        link.Go(Stage.Planet);
                },true,boarding);
                launch=launchLabel.transform.parent.GetComponent<Button>();
            }
            boarding.gameObject.SetActive(false);
        }

        private void ToggleBoarding()
        {
            if (page!=null || run.Loading || steam.OverlayActive || !link.SetAboard(!link.Aboard,deckEye)) return;
            focused=false;
            lastCount=0;
            if (link.Aboard)
            {
                playerView.Hide();
                view.ShowShuttle();
            }
            else
            {
                PlaceDeckCamera();
                view.Camera.fieldOfView=Expedition.Fov;
            }
        }

        private void UpdateBoarding()
        {
            int count=link.PassengerCount, total=link.PlayerCount;
            if (count==lastSeats && total==lastTotal) return;
            lastSeats=count;
            lastTotal=total;
            seats.text=$"В челноке   {count}/{total}";
            boardingStatus.text=count<total ? "Ждём экипаж" : link.Leader ? "Все на борту" : "Ждём старта от хоста";
            if (launch==null) return;
            launch.interactable=link.CanLaunch;
            launch.targetGraphic.color=launch.interactable ? Gold : new Color(.14f,.2f,.27f);
            launchLabel.color=launch.interactable ? Ink : new Color(.65f,.72f,.79f);
        }
    }
}
