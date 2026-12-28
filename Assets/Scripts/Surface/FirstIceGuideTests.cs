#if UNITY_EDITOR
using System;
using LittlePlanet.UI;
using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    internal static class FirstIceGuideTests
    {
        private static void Check(bool value,string message)
        {
            if (!value) throw new InvalidOperationException("First ice: "+message);
        }

        [UnityEditor.MenuItem("Tools/Little Planet/Проверить подсказку первой высадки")]
        internal static void Run()
        {
            var cue=new FirstIceGuide();
            foreach (int shift in new[]{0,1,2})
            for (int site=0;site<LandingSites.MaxSites;site++)
            foreach (bool preview in new[]{false,true})
            foreach (bool trial in new[]{false,true})
            {
                cue.Begin(shift,site,preview,trial);
                Check(cue.Active==(shift==1 && site==0 && !preview && !trial) && !cue.Visible,"shift gate");
            }
            cue.Begin(1,0,false,false);
            cue.Tick(null,default,default,default,0,10,false);
            Check(cue.Active && !cue.Visible,"menu consumed guidance");
            cue.Tick(null,default,default,default,0,FirstIceGuide.Duration,true);
            Check(!cue.Active && !cue.Visible,"timeout");
            cue.Begin(1,0,false,false);
            cue.Dismiss();
            cue.Tick(null,default,default,default,0,.1f,true);
            Check(!cue.Active && !cue.Visible,"manual dismissal");

            // Synthetic southern and northern bases keep these checks
            // independent of the current workshop map and its starting tile.
            var reach=new CrewResearch().Value(Research.BurnerReach);
            foreach (float y in new[]{-.2f,.2f})
            {
                var centre=new Vector3(0,y,Mathf.Sqrt(1-y*y));
                for (int slot=0;slot<PlanetSteamSession.PlayerLimit;slot++)
                {
                    var up=LandingSites.Slot(centre,Vector3.right,slot,120);
                    var dir=FirstIceGuide.Direction(up,0);
                    Check(Vector3.Dot(Vector3.Cross(Vector3.up,up).normalized,dir)>.7f,"starter heading");
                    float distance=PlanetIce.EyeHeight/-Vector3.Dot(up,dir);
                    var hit=up*(120+PlanetIce.EyeHeight)+dir*distance;
                    Check(distance<reach && Mathf.Abs(hit.normalized.y)<Mathf.Abs(up.y),"range or latitude");
                }
            }

            foreach (var size in new[]{new Vector2(1024,768),new Vector2(1920,1080),new Vector2(2560,1080)})
            {
                foreach (var p in new[]{new Vector3(.5f,.5f,1),new Vector3(.4f,.7f,1),new Vector3(4,2,1),
                    new Vector3(-1,.5f,1),new Vector3(.5f,-1,1),new Vector3(.5f,.5f,0)})
                {
                    var pin=EclipseHud.FirstIcePosition(size,p,0,out var arrow);
                    Check(Mathf.Abs(pin.x)<=size.x*.5f-112 && Mathf.Abs(pin.y)<=size.y*.5f-190,"screen margins");
                    Check(Mathf.Abs(pin.x)>100 || Mathf.Abs(pin.y)>50,"reticle occlusion");
                    Check(Mathf.Abs(arrow.sqrMagnitude-1)<.001f,"pointer");
                }
                foreach (float turn in new[]{-170f,170f})
                foreach (float z in new[]{-2f,.6f})
                {
                    var pin=EclipseHud.FirstIcePosition(size,new Vector3(.5f,.5f,z),turn,out var arrow);
                    Check(pin.x*turn>0 && arrow.x*turn>0,"mirrored turn");
                }
            }
            Debug.Log("Проверены условия первой высадки, направление, восемь мест и границы метки.");
        }

        // Call on the intact surface after the landing colliders are active.
        // Read-only probes, independent of camera state, input and Steam.
        internal static void CheckSurface(Planet planet)
        {
            var ice=planet.Ice;
            var start=planet.Sites.Normal(0);
            var look=planet.Sites.Look(0);
            float reach=new CrewResearch().Value(Research.BurnerReach);
            for (int slot=0;slot<PlanetSteamSession.PlayerLimit;slot++)
            {
                var up=LandingSites.Slot(start,look,slot,planet.Radius);
                var eye=up*(ice.Ground(up)+PlanetIce.EyeHeight);
                var heading=Vector3.ProjectOnPlane(look,up).normalized;
                var cue=new FirstIceGuide();
                cue.Begin(1,0,false,false);
                cue.Tick(ice,eye,up,heading,reach,.03f,true);
                var point=cue.Point;
                Check(cue.Visible && ice.InBelt(point) && (point-eye).magnitude<=reach,$"ice slot {slot}");
                Check(Mathf.Abs(cue.Turn)<45 && Mathf.Abs(point.normalized.y)<Mathf.Abs(up.y),$"bearing slot {slot}");
                cue.Tick(ice,eye,up,-heading,reach,.03f,true);
                Check(cue.Point==point && Mathf.Abs(cue.Turn)>135,$"turn slot {slot}");
                cue.Dismiss();
                Check(!cue.Visible,"dismiss after aim");
            }
        }
    }
}
#endif
