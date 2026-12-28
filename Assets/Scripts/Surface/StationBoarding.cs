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
        private int lastSeats=-1, lastTotal=-1, plotted=-1, unlocked=-1, boost=-1;
        private RectTransform routes, destinations;
        private LandingChart landingChart;

        private void BoardingPanel()
        {
            float half=480;
            boarding=Box(canvas,"Shuttle",0,77,half*2,100,new Vector2(.5f,0));
            Paint(boarding,Ink,true);
            Symbol(boarding,EclipseGlyph.Shape.Horizon,0,49,half*2,6,Ice);
            seats=Caption(boarding,"",238-half,14,434,22,Color.white,TextAlignmentOptions.Left);
            boardingStatus=Caption(boarding,"",238-half,-16,434,17,Ice,TextAlignmentOptions.Left);
            Choice("E    Выйти",link.Leader ? 84 : 360,0,180,()=>{ if (link.Aboard) ToggleBoarding(); },parent:boarding);
            if (link.Leader)
            {
                launchLabel=Choice("Начать смену",325,0,270,()=>{
                    if (page==null && !run.Loading && !steam.OverlayActive && link.CanLaunch)
                        link.Go(Stage.Planet);
                },true,boarding);
                launch=launchLabel.transform.parent.GetComponent<Button>();
            }
            boarding.gameObject.SetActive(false);
        }

        private void Chart(bool global,float height)
        {
            if (landingChart!=null && landingChart.Global==global) return;
            if (routes!=null)
            {
                routes.gameObject.SetActive(false);
                Destroy(routes.gameObject);
                destinations=null;
            }
            // The lower edge stays attached to the launch controls.
            routes=Box(boarding,"Landing sites",0,50+(height+150)*.5f,960,height+150);
            Paint(routes,Ink,true);
            var map=Box(routes,"Chart",0,16,LandingChart.Width,height);
            Paint(map,new Color(.02f,.09f,.13f));
            landingChart=Box(map,"Terrain",0,0,LandingChart.Width,height).gameObject.AddComponent<LandingChart>();
            landingChart.Global=global;
            landingChart.raycastTarget=false;
            Paint(Box(map,"Equator",0,0,LandingChart.Width,1),new Color(.70f,.96f,1,.38f));
        }

        private void UpdateDestinations()
        {
            int level=link.Lab.Level(Research.Transfer);
            if (plotted==link.LandingIndex && unlocked==link.OpenSites && boost==level) return;
            lastSeats=-1;
            plotted=link.LandingIndex;
            unlocked=link.OpenSites;
            boost=level;
            var sites=link.Sites;
            bool global=sites.HasPoles && unlocked>=sites.BaseCount;
            float height=global ? LandingChart.WorldHeight : LandingChart.Height;
            int count=global ? sites.Count : sites.BaseCount;
            Chart(global,height);
            if (destinations!=null)
            {
                destinations.gameObject.SetActive(false);
                Destroy(destinations.gameObject);
            }
            destinations=Box(routes,"Flight plan",0,0,960,height+150);
            float header=height*.5f+49;
            Caption(destinations,$"Место высадки   {unlocked}/{count}",-316,header,288,22,Color.white,TextAlignmentOptions.Left);
            string guide=!link.Leader ? "Место высадки выбирает хост" :
                global && unlocked<count ? "Полярные площадки   ·   Мастерская   /   Климат" :
                unlocked==1 && count>1 ? "Новые площадки   ·   Терминал   /   Корабль   /   Навигация" :
                boost>0 ? "На поверхности доступен один перелёт за смену" : "Выберите площадку перед вылетом";
            Caption(destinations,guide,154,header,612,18,Ice,TextAlignmentOptions.Right);
            float spacing=928f/count;
            for (int i=0;i<count;i++)
            {
                int index=i;
                bool selected=plotted==i, locked=i>=unlocked;
                Color accent=selected ? Gold : locked ? Dim : Lagoon;
                var normal=sites.Normal(i);
                Vector2 point=LandingChart.Point(normal,global);
                float mx=Mathf.Clamp(point.x,-440,440);
                float my=Mathf.Clamp(point.y,8-height*.5f,height*.5f-8);
                var marker=Box(destinations,"Site "+i,mx,16+my,36,36);
                var pin=PanelFill(marker,locked ? Ink : accent,true);
                Caption(marker,(i+1).ToString(),0,0,34,18,locked ? Dim : Ink).fontStyle=FontStyles.Bold;
                var tile=Box(destinations,sites.Name(i),spacing*(i+.5f-count*.5f),-height*.5f-31,spacing-8,62);
                Color tint=selected ? Gold : locked ? new Color(.06f,.12f,.17f) : Picked;
                var image=PanelFill(tile,tint,true);
                if (locked) Padlock(-spacing*.5f+24,10,.58f,Dim,tile);
                else Caption(tile,(i+1).ToString("00"),-spacing*.5f+24,11,36,16,selected ? Ink : Lagoon);
                var label=Caption(tile,global ? sites.ShortName(i) : sites.Name(i),14,11,spacing-56,19,
                    selected ? Ink : locked ? Dim : Color.white);
                label.enableAutoSizing=true;
                label.fontSizeMin=15;
                label.fontSizeMax=19;
                var region=Caption(tile,SurfaceBiome.Name(normal),0,-13,spacing-18,16,
                    selected ? Ink : locked ? Dim : LandingChart.Accent(normal));
                region.enableAutoSizing=true;
                region.fontSizeMin=14;
                region.fontSizeMax=16;
                if (locked || selected || !link.Leader) continue;
                void Bind(RectTransform hit,Graphic target)
                {
                    var button=hit.gameObject.AddComponent<EclipseButton>();
                    button.targetGraphic=target;
                    button.navigation=new Navigation{mode=Navigation.Mode.None};
                    button.transition=Selectable.Transition.None;
                    button.Hover=over=>image.color=over ? Color.Lerp(tint,Color.white,.14f) : tint;
                    button.onClick.AddListener(()=>{
                        if (page==null && !run.Loading && !steam.OverlayActive) link.SelectLanding(index);
                    });
                }
                Bind(tile,image);
                Bind(marker,pin);
            }
        }

        private void ToggleBoarding()
        {
            if (page!=null || run.Loading || steam.OverlayActive || !link.SetAboard(!link.Aboard,deckEye)) return;
            focused=false;
            lastCount=-1;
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
            UpdateDestinations();
            int count=link.PassengerCount, total=link.PlayerCount;
            if (count==lastSeats && total==lastTotal) return;
            lastSeats=count;
            lastTotal=total;
            seats.text=$"{link.Sites.Name(plotted)}    ·    В челноке   {count}/{total}";
            boardingStatus.text=count<total ? "Ждём экипаж" : link.Sites.Description(plotted);
            if (launch==null) return;
            launch.interactable=link.CanLaunch;
            launch.targetGraphic.color=launch.interactable ? Gold : new Color(.14f,.2f,.27f);
            launchLabel.color=launch.interactable ? Ink : new Color(.65f,.72f,.79f);
        }
    }
}
