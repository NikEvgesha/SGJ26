using LittlePlanet.PlanetSystem;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Shape=LittlePlanet.UI.EclipseGlyph.Shape;

namespace LittlePlanet.UI
{
    internal sealed partial class EclipseHud
    {
        private TMP_Text scannerHint, waterDistance;
        private RectTransform waterPin, waterPointer;
        private Vector3? waterTarget;
        private int lastDecimetres=-1;

        private void MakeScannerHud()
        {
            var lab=run.Link.Lab;
            if (!lab.HasScanner) return;
            scannerHint=Label(root,new(1,0),-262,54,400,20,
                $"T   Сканер воды   ·   {lab.Value(Research.ScanRadius):0} м",TextAlignmentOptions.Right,2);
            var cyan=new Color(.32f,.92f,1);
            scannerHint.color=cyan;
            waterPin=Rect(root,"Water marker",Middle,0,0,182,48);
            Draw<Image>(waterPin,new Color(.015f,.075f,.13f,.94f));
            var drop=Glyph(waterPin,Shape.Drop,-67,0,54,54,cyan);
            drop.rectTransform.localScale=Vector3.one*.64f;
            waterDistance=Label(waterPin,Middle,18,0,140,19,"");
            waterPointer=Glyph(waterPin,Shape.Pointer,0,-34,32,32,cyan).rectTransform;
            waterPin.gameObject.SetActive(false);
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
                Notice($"В радиусе {radius:0} м воды нет");
            }
        }

        private void UpdateScannerHud()
        {
            if (scannerHint==null) return;
            bool active=run.Link.Target==Stage.Planet && surface.Ready && !planet.MenuOpen && !surface.Steam.OverlayActive;
            scannerHint.enabled=active;
            waterPin.gameObject.SetActive(active && waterTarget.HasValue);
            if (!waterPin.gameObject.activeSelf) return;

            var point=waterTarget.Value;
            int dm=Mathf.RoundToInt(Vector3.Distance(surface.Feet,point)*10);
            if (dm!=lastDecimetres)
            {
                lastDecimetres=dm;
                waterDistance.text=$"Вода   {dm/10},{dm%10} м";
            }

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
            var limit=Vector2.Max(Vector2.one,size*.5f-new Vector2(140,182));
            float ratio=Mathf.Max(Mathf.Abs(offset.x)/limit.x,Mathf.Abs(offset.y)/limit.y);
            Vector2 direction;
            if (behind || ratio>1)
            {
                direction=offset.normalized;
                waterPin.anchoredPosition=offset/ratio;
            }
            else
            {
                direction=Vector2.down;
                waterPin.anchoredPosition=offset+Vector2.up*42;
            }
            var extent=Mathf.Min(91/Mathf.Max(.001f,Mathf.Abs(direction.x)),24/Mathf.Max(.001f,Mathf.Abs(direction.y)));
            waterPointer.anchoredPosition=direction*(extent+12);
            waterPointer.localRotation=Quaternion.Euler(0,0,Vector2.SignedAngle(Vector2.up,direction));
        }
    }
}
