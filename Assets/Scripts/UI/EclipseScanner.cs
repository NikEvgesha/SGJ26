using LittlePlanet.PlanetSystem;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Shape=LittlePlanet.UI.EclipseGlyph.Shape;

namespace LittlePlanet.UI
{
    internal sealed partial class EclipseHud
    {
        private enum Landmark { Water, Sapling, Tree, Shuttle }
        private TMP_Text scannerHint, pinDistance;
        private RectTransform surfacePin;
        private EclipseGlyph pinIcon, pinPointer;
        private Vector3? waterTarget;
        private Landmark lastLandmark;
        private int lastDecimetres=-1;
        private float landingMarkerUntil;
        private static readonly Color ScanCyan=new(.32f,.92f,1), TreeMint=new(.56f,1,.74f);

        private void MakeScannerHud()
        {
            waterTarget=null;
            landingMarkerUntil=-1;
            lastDecimetres=-1;
            var lab=run.Link.Lab;
            if (lab.HasScanner)
            {
                if (scannerHint==null)
                    scannerHint=Label(root,new(1,0),-262,54,400,20,"",TextAlignmentOptions.Right,2);
                scannerHint.text=$"T   Сканер воды   ·   {lab.Value(Research.ScanRadius):0} м";
                scannerHint.color=ScanCyan;
                scannerHint.enabled=false;
            }
            else if (scannerHint!=null)
            {
                Destroy(scannerHint.gameObject);
                scannerHint=null;
            }
            // One pin for both activities. Finding the tree never requires a scanner.
            if (surfacePin==null)
            {
                surfacePin=Rect(root,"Surface landmark",Middle,0,0,182,48);
                Draw<Image>(surfacePin,new Color(.015f,.075f,.13f,.94f));
                pinIcon=Glyph(surfacePin,Shape.Drop,-67,0,54,54,ScanCyan);
                pinIcon.rectTransform.localScale=Vector3.one*.64f;
                pinDistance=Label(surfacePin,Middle,18,0,140,19,"");
                pinDistance.enableAutoSizing=true;
                pinDistance.fontSizeMin=14;
                pinDistance.fontSizeMax=19;
                pinPointer=Glyph(surfacePin,Shape.Pointer,0,-34,32,32,ScanCyan);
            }
            surfacePin.gameObject.SetActive(false);
        }

        private void ScanWater()
        {
            float radius=run.Link.Lab.Value(Research.ScanRadius);
            if (planet.Ice.FindWater(surface.Feet,radius,out var point))
            {
                waterTarget=point;
                PlayLog.Event($"scan radius={radius:0} found=true");
                Notice("Обнаружена вода");
            }
            else
            {
                waterTarget=null;
                PlayLog.Event($"scan radius={radius:0} found=false");
                Notice($"В радиусе {radius:0} м нет доступной воды");
            }
        }

        private void UpdateScannerHud()
        {
            bool active=run.Link.Target==Stage.Planet && surface.Ready && !surface.InFlight && !surface.Restoring &&
                !planet.MenuOpen && !surface.Steam.OverlayActive && BugReportWindow.Current==null;
            if (scannerHint!=null) scannerHint.enabled=active;
            if (active)
            {
                // Start on the local player's actual landing, including a late join.
                if (landingMarkerUntil<0) landingMarkerUntil=Time.unscaledTime+5;
                if (run.Link.CanPlot && !surface.NearPad && (run.Link.Course>=0 || surface.PadRequested))
                {
                    var pad=surface.ShuttlePad;
                    float distance=Vector3.Angle(pad,surface.Feet)*Mathf.Deg2Rad*planet.Radius;
                    PlaceLandmark(Landmark.Shuttle,pad+pad.normalized*1.8f,distance);
                    return;
                }
                if (waterTarget is Vector3 water)
                {
                    PlaceLandmark(Landmark.Water,water,Vector3.Distance(surface.Feet,water));
                    return;
                }
                if ((surface.WaterMode || Time.unscaledTime<landingMarkerUntil) &&
                    planet.Ice.Volume.TryGetTree(out var foot))
                {
                    float distance=Vector3.Distance(surface.Feet,foot);
                    if (distance>3)
                    {
                        float progress=planet.Ice.Volume.TreeProgress;
                        var crown=foot+foot.normalized*Mathf.Lerp(.2f,1.71f,progress);
                        PlaceLandmark(progress>=1 ? Landmark.Tree : Landmark.Sapling,crown,distance);
                        return;
                    }
                }
            }
            if (surfacePin.gameObject.activeSelf) surfacePin.gameObject.SetActive(false);
        }

        private void PlaceLandmark(Landmark kind,Vector3 point,float distance)
        {
            bool tree=kind is Landmark.Tree or Landmark.Sapling;
            bool shuttle=kind==Landmark.Shuttle;
            if (lastLandmark!=kind || lastDecimetres<0)
            {
                pinIcon.shape=shuttle ? Shape.Rise : tree ? Shape.Seedling : Shape.Drop;
                pinIcon.SetVerticesDirty();
                pinIcon.color=pinPointer.color=shuttle ? new Color(1,.8f,.48f) : tree ? TreeMint : ScanCyan;
                pinDistance.color=tree ? TreeMint : Color.white;
            }
            int dm=Mathf.RoundToInt(distance*10);
            if (dm!=lastDecimetres || lastLandmark!=kind)
            {
                lastDecimetres=dm;
                lastLandmark=kind;
                string label=shuttle ? "Челнок" : tree ? (kind==Landmark.Tree ? "Дерево" : "Саженец") : "Вода";
                pinDistance.text=$"{label}   {dm/10},{dm%10} м";
            }
            if (!surfacePin.gameObject.activeSelf) surfacePin.gameObject.SetActive(true);
            var camera=surface.View;
            var world=planet.transform.TransformPoint(point);
            var screen=camera.WorldToViewportPoint(world);
            var size=root.rect.size;
            var offset=new Vector2((screen.x-.5f)*size.x,(screen.y-.5f)*size.y);
            // Behind the camera the perspective projection is mirrored. Use camera
            // axes directly, including when the point crosses the camera plane.
            bool behind=screen.z<=camera.nearClipPlane;
            if (behind)
            {
                var local=camera.transform.InverseTransformPoint(world);
                offset=new Vector2(local.x,local.y);
                if (offset.sqrMagnitude<.0001f) offset=Vector2.down;
            }
            // Leave space for the shift counters plus the pin's own height.
            var limit=Vector2.Max(Vector2.one,size*.5f-new Vector2(140,216));
            float ratio=Mathf.Max(Mathf.Abs(offset.x)/limit.x,Mathf.Abs(offset.y)/limit.y);
            Vector2 direction;
            if (behind || ratio>1)
            {
                direction=offset.normalized;
                surfacePin.anchoredPosition=offset/ratio;
            }
            else
            {
                direction=Vector2.down;
                var pos=offset+Vector2.up*42;
                // Leave the central tool glyph and reticle clear even when aimed
                // directly at the canopy. Keep the pin above the hanging flowers.
                if ((tree || shuttle) && Mathf.Abs(pos.x)<118 && pos.y> -61) pos.y=Mathf.Max(90,pos.y);
                surfacePin.anchoredPosition=pos;
            }
            var extent=Mathf.Min(91/Mathf.Max(.001f,Mathf.Abs(direction.x)),24/Mathf.Max(.001f,Mathf.Abs(direction.y)));
            pinPointer.rectTransform.anchoredPosition=direction*(extent+12);
            pinPointer.rectTransform.localRotation=Quaternion.Euler(0,0,Vector2.SignedAngle(Vector2.up,direction));
        }
    }
}
