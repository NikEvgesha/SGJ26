using UnityEngine;
using UnityEngine.UI;
using Shape=LittlePlanet.UI.EclipseGlyph.Shape;

namespace LittlePlanet.UI
{
    internal sealed partial class EclipseHud
    {
        private const float PinHalfWidth=96, PinHalfHeight=21;
        private RectTransform firstIcePin,firstIcePointer;

        private void UpdateFirstIce()
        {
            var guide=surface.FirstIce;
            if (!guide.Visible || !toolOverlay.gameObject.activeSelf || surfacePin.gameObject.activeSelf ||
                surface.Restoring || surface.InFlight || BugReportWindow.Current!=null)
            {
                if (firstIcePin!=null && firstIcePin.gameObject.activeSelf) firstIcePin.gameObject.SetActive(false);
                return;
            }
            if (firstIcePin==null)
            {
                firstIcePin=Rect(toolOverlay,"First ice",Middle,0,0,PinHalfWidth*2,PinHalfHeight*2);
                Draw<Image>(firstIcePin,Ink);
                Glyph(firstIcePin,Shape.Snowflake,-74,0,64,64,ScanCyan).rectTransform.localScale=Vector3.one*.36f;
                Label(firstIcePin,Middle,-39,0,46,19,"Лёд");
                Draw<Image>(Rect(firstIcePin,"Key",Middle,4,0,25,24),Halo);
                Label(firstIcePin,Middle,4,0,24,16,"H").color=Ink;
                Label(firstIcePin,Middle,54,0,74,16,"скрыть").color=Halo;
                firstIcePointer=Glyph(firstIcePin,Shape.Pointer,0,0,32,32,Ink).rectTransform;
                Glyph(firstIcePointer,Shape.Pointer,0,0,32,32,ScanCyan).rectTransform.localScale=Vector3.one*.73f;
            }
            if (!firstIcePin.gameObject.activeSelf) firstIcePin.gameObject.SetActive(true);
            // Project through the actual camera after PlayerView.Place, including
            // shoulder offset, collisions and any fallback to first person.
            var camera=surface.View;
            var p=camera.WorldToViewportPoint(planet.transform.TransformPoint(guide.Point));
            var position=FirstIcePosition(root.rect.size,p,guide.Turn,out var direction);
            firstIcePin.anchoredPosition=position;
            float edge=Mathf.Min(PinHalfWidth/Mathf.Max(.001f,Mathf.Abs(direction.x)),
                PinHalfHeight/Mathf.Max(.001f,Mathf.Abs(direction.y)));
            firstIcePointer.anchoredPosition=direction*(edge+11);
            firstIcePointer.localRotation=Quaternion.Euler(0,0,Vector2.SignedAngle(Vector2.up,direction));
        }

        internal static Vector2 FirstIcePosition(Vector2 size,Vector3 viewport,float turn,out Vector2 direction)
        {
            var limit=Vector2.Max(Vector2.one,size*.5f-new Vector2(PinHalfWidth+40,195));
            // A third-person camera can see the target behind the astronaut's
            // back. Use the player's bearing for turning, not a mirrored pin.
            if (Mathf.Abs(turn)>95 || viewport.z<=.02f && Mathf.Abs(turn)>45)
            {
                direction=turn<0 ? Vector2.left : Vector2.right;
                return direction*limit.x;
            }
            var target=new Vector2((viewport.x-.5f)*size.x,(viewport.y-.5f)*size.y);
            if (viewport.z<=.02f) target=Vector2.down*size.y;
            float ratio=Mathf.Max(Mathf.Abs(target.x)/limit.x,Mathf.Abs(target.y)/limit.y);
            if (ratio>1)
            {
                direction=target.normalized;
                return target/ratio;
            }
            // Keep the lower right clear for the burner. In shoulder view
            // place the cue beside the reticle, away from the astronaut.
            if (target.x>120 && target.y<40)
            {
                direction=Vector2.down;
                return target+Vector2.up*51;
            }
            if (target.x>24 && target.x<=120 && Mathf.Abs(target.y)<95 &&
                target.x+125<limit.x)
            {
                direction=Vector2.left;
                return target+Vector2.right*125;
            }
            var pos=target;
            pos.y=target.y>20 ? Mathf.Max(82,target.y+47) : Mathf.Min(-65,target.y-47);
            pos.y=Mathf.Clamp(pos.y,-limit.y,limit.y);
            direction=target.y>pos.y ? Vector2.up : Vector2.down;
            return pos;
        }
    }
}
