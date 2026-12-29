using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    internal sealed partial class ClubView
    {
        private readonly Transform[] handDarts=new Transform[2];
        private readonly DartPose[] poses=new DartPose[2];
        private SurfaceGear practicePlayer;
        private Vector2 aim;
        private float power;
        private int flying=-1;

        private Transform MakeDart(int side)
        {
            int color=side==0?Coral:Blue;
            var dart=Group(root,"Dart");
            var shaft=Group(dart,"Barrel");
            shaft.localRotation=Quaternion.Euler(90,0,0);
            Disc(shaft,-.035f,.004f,.07f,Light);
            Disc(shaft,-.107f,.013f,.092f,Night);
            Disc(shaft,-.077f,.014f,.023f,color);
            Disc(shaft,-.142f,.014f,.011f,Light);
            Disc(shaft,-.199f,.006f,.095f,color);
            for (int i=0;i<2;i++)
            {
                var fin=Group(dart,"Flight");
                fin.localRotation=Quaternion.Euler(0,0,45+i*90);
                Part(fin,new(0,0,-.226f),new(.006f,.068f,.063f),color);
                Part(fin,new(0,0,-.251f),new(.007f,.069f,.008f),side==0?Golden:Glow);
            }
            dart.gameObject.SetActive(false);
            return dart;
        }

        internal DartPose ThrowPose(int side) => poses[side];

        internal void ShowDart(int side,in DartPose pose,Vector3 grip)
        {
            if (!pose.InHand) return;
            var dart=handDarts[side];
            dart.SetLocalPositionAndRotation(grip+pose.Direction*Vector3.forward*DartPose.Point,pose.Direction);
            dart.gameObject.SetActive(true);
        }

        private static Vector3 Impact(Vector2 hit) => Target+new Vector3(hit.x,hit.y,DartDepth(hit));

        private void DrawDarts(ClubMatch game,float dt)
        {
            // Interpolate lower-rate aim updates until the authoritative release locks the shot.
            float blend=game.Drawing && game.Delay<=0 ? 1-Mathf.Exp(-16*dt) : 1;
            aim=Vector2.Lerp(aim,game.DartAim,blend);
            power=Mathf.Lerp(power,game.DartPower,blend);
            for (int side=0;side<2;side++)
            {
                handDarts[side].gameObject.SetActive(false);
                poses[side]=new DartPose(game,side,aim,power);
            }
            if (game.Seats[1]==ClubMatch.Bot)
            {
                if (practicePlayer==null)
                {
                    practicePlayer=new SurfaceGear(root.parent,false,true);
                    practicePlayer.Visible(true);
                }
                var style=default(SuitStyle);
                style.ToggleBody();
                style.TintRgb(1,0,0x1b9cc7);
                style.TintRgb(0,1,0x1b9cc7);
                practicePlayer.Furniture(DartPose.FirstPlace+1,style,this,dt);
            }
            else if (practicePlayer!=null)
            {
                practicePlayer.Dispose();
                practicePlayer=null;
            }

            bool flight=game.Drawing && game.Delay>0 && game.Delay<=ClubMatch.Recover+ClubMatch.Flight;
            if (flying>=0 && (!flight || flying!=game.Throws))
            {
                darts[flying].gameObject.SetActive(false);
                flying=-1;
            }
            if (drawnHits!=game.HitMask)
            {
                drawnHits=game.HitMask;
                for (int i=0;i<darts.Length;i++)
                {
                    bool hit=(drawnHits & 1u<<i)!=0;
                    darts[i].gameObject.SetActive(hit);
                    if (!hit) continue;
                    Vector3 end=Impact(game.Hits[i]);
                    var tangent=end-DartPose.Stance(i%2)-Vector3.up*(1.53f+DartPose.Arc);
                    darts[i].SetLocalPositionAndRotation(end,Quaternion.LookRotation(tangent));
                }
            }
            if (!flight || game.Throws>=darts.Length) return;
            flying=game.Throws;
            var pose=poses[game.Turn];
            var start=pose.Feet+pose.Facing*pose.ReleaseGrip+pose.Direction*Vector3.forward*DartPose.Point;
            var delta=Impact(game.Landing)-start;
            float t=Mathf.Clamp01(1-(game.Delay-ClubMatch.Recover)/ClubMatch.Flight);
            var lift=Vector3.up*DartPose.Arc;
            darts[flying].SetLocalPositionAndRotation(start+delta*t+lift*(t*(1-t)),
                Quaternion.LookRotation(delta+lift*(1-2*t)));
            darts[flying].gameObject.SetActive(true);
        }
    }
}
