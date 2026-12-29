using UnityEngine;
using UnityEngine.InputSystem;

namespace LittlePlanet.PlanetSystem
{
    internal sealed partial class StationScene
    {
        private SurfaceGear seatedSuit;
        private bool sideCamera;
        private float intro;

        private void MoveOnDeck(ref Vector3 p,Vector3 step,bool jump,float dt)
        {
            if (jump && jumpSpeed==0 && jumpHeight<=StationSeats.Height(p)) jumpSpeed=5;
            // Substep vertical motion as well: a narrow backrest must catch a
            // descending player even on a sprint or a slow frame.
            int slices=Mathf.Max(1,Mathf.CeilToInt(step.magnitude/.085f));
            step/=slices;
            float t=dt/slices;
            for (int i=0;i<slices;i++)
            {
                const float gravity=19;
                jumpHeight+=t*(jumpSpeed-.5f*gravity*t);
                jumpSpeed-=gravity*t;
                Land(p);
                if (view.CanWalk(p+Vector3.right*step.x,jumpHeight)) p.x+=step.x;
                if (view.CanWalk(p+Vector3.forward*step.z,jumpHeight)) p.z+=step.z;
                Land(p);
            }
        }

        private void Land(Vector3 p)
        {
            float support=StationSeats.Height(p);
            if (jumpHeight>support) return;
            jumpHeight=support;
            jumpSpeed=0;
        }

        private int SeatHint()
        {
            if (jumpSpeed!=0 || link.Aboard) return -1;
            int seat=StationSeats.LookAt(deckEye,Quaternion.Euler(pitch,yaw,0)*Vector3.forward);
            return seat>=0 && (seat>=2 || club.Games[1].Seats[0]==ClubMatch.Empty) ? seat : -1;
        }

        private void SeatCamera(int seat)
        {
            var p=StationSeats.All[seat].Base;
            Vector3 offset=seat<2 ? new Vector3(-1.92f,1.55f,seat==0?.63f:-.63f) :
                new Vector3(p.x>0?-.86f:.86f,1.78f,-1.98f);
            var look=p+Vector3.up*.858f;
            view.Camera.transform.SetPositionAndRotation(transform.TransformPoint(p+offset),
                transform.rotation*Quaternion.LookRotation(look-p-offset));
            view.Camera.fieldOfView=54;
        }

        private bool Rest(Keyboard keys)
        {
            int seat=club.Resting(club.Me);
            if (seat<0 && (seatedSuit==null || !seatedSuit.AtSeat)) return false;
            if (seat>=0 && keys!=null && Application.isFocused && !steam.OverlayActive &&
                (keys.eKey.wasPressedThisFrame || keys.spaceKey.wasPressedThisFrame || keys.escapeKey.wasPressedThisFrame))
                club.Request(1,ClubAction.Stand);
            seatedSuit??=new SurfaceGear(transform,false,true);
            seatedSuit.Visible(true);
            playerView.Hide();
            if (seatedSuit.Furniture(seat,SuitStyle.Current,pieces,Time.unscaledDeltaTime))
            {
                SeatCamera(seatedSuit.SeatIndex);
                beacon.gameObject.SetActive(seat>=0);
                marker.text="E   Встать      ·      Пробел";
                deckKeys.text="E   Встать";
                return true;
            }
            seatedSuit.Visible(false);
            view.Camera.fieldOfView=Expedition.Fov;
            focused=false;
            ShowCrewStatus();
            PlaceDeckCamera();
            return true;
        }

        private void TableCamera(ClubMatch game,int side,bool cinematic)
        {
            bool hockey=game.Game==Table.Hockey;
            Vector3 target=hockey?ClubView.Ice:ClubView.Board;
            Vector3 top=Vector3.up*(hockey?2.40f:1.62f);
            float blend=cinematic?1:Mathf.SmoothStep(0,1,Mathf.Clamp01(intro/.43f));
            Vector3 offset=hockey?new Vector3(3.61f,1.88f,-.32f):new Vector3(-2.62f,1.42f,-.22f);
            if (side==1) offset.z*=-1;
            var cam=view.Camera;
            Vector3 boom=Vector3.Slerp(top,offset,blend);
            Vector3 up=Vector3.Lerp(side==1?Vector3.back:Vector3.forward,Vector3.up,blend);
            cam.transform.SetPositionAndRotation(target+boom,Quaternion.LookRotation(-boom,up));
            cam.fieldOfView=Mathf.Lerp(hockey?91:55,hockey?57:54,blend);
            crew.Visible(blend>.01f);
        }

        private bool pickupView;
        private void DartCamera(ClubMatch game,int side)
        {
            var cam=view.Camera;
            pickupView=false;
            if ((!game.Playing && game.Result<0) || (side>=0 && sideCamera))
            {
                cam.transform.SetPositionAndRotation(ClubView.Target+Vector3.back*2.62f,Quaternion.identity);
                cam.fieldOfView=41;
                return;
            }
            bool wide=side<0 && !sideCamera;
            int actor=game.Thrower;
            var feet=DartPose.Stance(actor);
            pickupView=!wide && game.Playing && (game.Drawing ? game.DrawTime<.45f : game.Delay<=0);
            Vector3 eye=wide ? new Vector3(-1.47f,3.31f,8.32f) :
                feet+(actor==0?new Vector3(.51f,1.55f,-.92f):new Vector3(.79f,1.55f,-.85f));
            Vector3 target=wide ? new Vector3(-3,2.36f,11.41f) : ClubView.Target+new Vector3(-.08f,-.18f,0);
            if (pickupView)
            {
                eye=feet+new Vector3(actor==0?-.78f:.78f,1.43f,1.57f);
                target=feet+new Vector3(0,1.26f,.14f);
            }
            cam.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
            cam.fieldOfView=wide?50:pickupView?46:33;
        }

        private void ShowPlayers(ClubMatch game,Keyboard keys,bool input)
        {
            int side=game.Seat(club.Me);
            if (input && keys.cKey.wasPressedThisFrame)
            {
                sideCamera=!sideCamera;
                intro=0;
            }
            intro=Mathf.Max(0,intro-Time.unscaledDeltaTime);
            bool darts=game.Game==Table.Darts;
            if (darts)
            {
                crew.Visible(true);
                DartCamera(game,side);
            }
            else TableCamera(game,side,sideCamera);
            if (side<0) return;
            seatedSuit??=new SurfaceGear(transform,false,true);
            bool visible=darts || sideCamera || intro>0;
            seatedSuit.Visible(visible);
            if (visible) seatedSuit.Furniture(club.PlaceOf(club.Me),SuitStyle.Current,pieces,Time.unscaledDeltaTime);
        }
    }
}
