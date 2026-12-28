using LittlePlanet.PlanetSystem;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Shape=LittlePlanet.UI.EclipseGlyph.Shape;

namespace LittlePlanet.UI
{
    internal sealed partial class EclipseHud
    {
        internal const float FlightDuration=2.2f;
        private RectTransform flight,flightSpark;
        private TMP_Text flightTitle,flightStatus;
        private Material flightSky;
        private Camera coveredCamera;
        private int coveredLayers;
        private CameraClearFlags coveredClear;
        private float takeoff,reveal;
        private bool transferring;
        private int flightReady,flightCrew;
        internal bool InFlight => flight!=null && flight.gameObject.activeSelf;
        internal bool LandingAllowed => !InFlight || Time.unscaledTime-takeoff>=FlightDuration;

        // Separate scene root: the surface HUD itself sleeps on the return trip.
        private void CreateFlight()
        {
            var obj=new GameObject("Shuttle flight",typeof(RectTransform),typeof(Canvas),
                typeof(CanvasScaler),typeof(GraphicRaycaster));
            flight=(RectTransform)obj.transform;
            var canvas=obj.GetComponent<Canvas>();
            canvas.renderMode=RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder=300;
            var scaler=obj.GetComponent<CanvasScaler>();
            scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution=new Vector2(1920,1080);
            scaler.matchWidthOrHeight=1;

            var backdrop=Rect(flight,"Transit",Middle,0,0,0,0);
            backdrop.anchorMin=Vector2.zero;
            backdrop.anchorMax=Vector2.one;
            var picture=Draw<RawImage>(backdrop,Color.white,true);
            picture.texture=Resources.Load<Texture2D>("PuffinTransit");
            flightSky=new Material(Resources.Load<Shader>("ShuttleFlight"));
            picture.material=flightSky;

            Glyph(flight,Shape.Horizon,0,-268,640,8,Halo);
            flightSpark=Glyph(flight,Shape.Dot,0,-268,40,40,new Color(1,.79f,.53f)).rectTransform;
            flightTitle=Label(flight,Middle,0,-218,800,33,"",TextAlignmentOptions.Center,8);
            flightStatus=Label(flight,Middle,0,-312,880,23,"",TextAlignmentOptions.Center,2);
            flightStatus.color=Halo;
        }

        internal void ShowFlight(bool toHub,bool flown=false)
        {
            transferring=false;
            if (flight==null) CreateFlight();
            flight.gameObject.SetActive(true);
            takeoff=Time.unscaledTime-(flown ? FlightDuration : 0);
            reveal=Time.unscaledTime+(flown ? .24f : 0);
            flightTitle.text=toHub ? "НА СТАНЦИЮ" : "К ПЛАНЕТЕ";
            flightStatus.text=toHub ? "Возвращение в хаб…" : "Подготовка к высадке…";
            flightReady=flightCrew=-1;
            Cursor.lockState=CursorLockMode.None;
            Cursor.visible=false;
        }

        internal void ShowTransfer(string from,string to)
        {
            ShowFlight(false);
            transferring=true;
            MakeScannerHud();
            flightTitle.text="ПЕРЕЛЁТ   ·   "+to.ToUpperInvariant();
            flightStatus.text=from+"    /    "+to+"     ·     Время смены идёт";
        }

        internal void TickFlight(ExpeditionLink link,bool prepared)
        {
            bool toHub=link.Target==Stage.Hub;
            if (link.Target==Stage.End || (transferring ? toHub || prepared && Time.unscaledTime-takeoff>=ExpeditionLink.TransferSeconds :
                toHub ? LandingAllowed : link.Running && prepared))
            {
                CloseFlight();
                return;
            }
            // Once the 3D flight has completed, a fast crew may only need a single
            // round trip. Keep the landing view instead of flashing the loading art.
            var overlay=flight.GetComponent<Canvas>();
            if (prepared && coveredCamera==null && Time.unscaledTime<reveal)
            {
                overlay.enabled=false;
                return;
            }
            overlay.enabled=true;
            // Only the overlay is visible. Skip the entire 3D world during streaming.
            if (coveredCamera==null && Camera.main is Camera cam)
            {
                coveredCamera=cam;
                coveredLayers=cam.cullingMask;
                coveredClear=cam.clearFlags;
                cam.cullingMask=0;
                cam.clearFlags=CameraClearFlags.SolidColor;
            }
            float t=Time.unscaledTime-takeoff;
            float climb=toHub ? 1 : -1;
            float bank=(-climb*5+2.25f*Mathf.Sin(2.5f*t)+.55f*Mathf.Sin(4.3f*t))*Mathf.Deg2Rad;
            float x=-.04f+.012f*Mathf.Sin(1.7f*t);
            float y=.081f+.017f*Mathf.Sin(2.35f*t)+.003f*Mathf.Sin(5*t);
            float aspect=Screen.width/(float)Mathf.Max(1,Screen.height);
            flightSky.SetVector("_Hull",new Vector4(x,y,Mathf.Sin(bank),Mathf.Cos(bank)));
            flightSky.SetVector("_Flight",new Vector4(t,aspect,climb,Mathf.SmoothStep(.25f,1,t/.23f)));

            float u=transferring ? Mathf.Clamp01(t/ExpeditionLink.TransferSeconds) : Mathf.Repeat(t/1.8f,1);
            flightSpark.anchoredPosition=new Vector2(Mathf.Lerp(-258,258,u),-268);
            flightSpark.localScale=Vector3.one*Mathf.Sin(u*Mathf.PI);
            if (transferring || toHub || !LandingAllowed) return;
            int ready=prepared ? link.LandingCount : -1, total=link.PlayerCount;
            if (flightReady==ready && flightCrew==total) return;
            flightReady=ready;
            flightCrew=total;
            flightStatus.text=prepared ? $"Ждём экипаж   ·   {ready}/{total} готовы" : "Синхронизация льда…";
        }

        private void CloseFlight()
        {
            if (coveredCamera!=null)
            {
                coveredCamera.cullingMask=coveredLayers;
                coveredCamera.clearFlags=coveredClear;
                coveredCamera=null;
            }
            flight.gameObject.SetActive(false);
            Cursor.visible=true;
        }
    }
}
