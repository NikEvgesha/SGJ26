using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    // One shared timeline in deck metres, independent of the viewing camera.
    internal readonly struct DartPose
    {
        internal static int FirstPlace => StationSeats.All.Length+2;
        internal static Vector3 Stance(int side) => new(side==0?-3.52f:-2.53f,StationSeats.Deck,10.35f);
        internal readonly Vector3 Feet,ReleaseGrip;
        internal readonly Quaternion Facing,Direction;
        internal readonly float Take,Raise,Pull,Swing,Follow,Relax,LookDown;
        internal readonly Vector2 Aim;
        internal readonly bool InHand;
        internal const float Point=.112f;
        internal const float Arc=4.905f*ClubMatch.Flight*ClubMatch.Flight;

        private static float Ease(float a,float b,float t) =>
            Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,t));

        internal DartPose(ClubMatch game,int side,Vector2 aim,float power)
        {
            Feet=Stance(side);
            Facing=Quaternion.LookRotation(Vector3.ProjectOnPlane(ClubView.Target-Feet,Vector3.up));
            bool acting=game.Thrower==side;
            float time=acting && game.Drawing ? game.DrawTime : 0;
            float elapsed=acting && game.Delay>0 ? ClubMatch.Flight+ClubMatch.Recover-game.Delay : -1;
            if (elapsed>=0) time=ClubMatch.Raise;
            InHand=game.Playing && (acting ? elapsed<0 : game.Throws<2*ClubMatch.DartsPerPlayer-1);
            Take=Ease(0,.295f,time);
            Raise=Ease(.295f,ClubMatch.Raise,time);
            LookDown=Ease(0,.21f,time)*(1-Ease(.32f,.64f,time));
            Swing=Ease(-ClubMatch.Release,0,elapsed);
            Follow=Ease(0,.14f,elapsed);
            Relax=Ease(.22f,ClubMatch.Flight+ClubMatch.Recover,elapsed);
            Pull=Raise*Mathf.Max(power,Ease(-ClubMatch.Release,-.14f,elapsed))*(1-Swing);
            Aim=acting?aim:Vector2.zero;
            ReleaseGrip=new Vector3(.168f+Aim.x*.10f,1.47f+Aim.y*.09f,.626f);
            var grip=Feet+Facing*ReleaseGrip;
            Vector3 launch=ClubView.Target+new Vector3(Aim.x,Aim.y+(power-.58f)*.85f+Arc,0)-grip;
            Direction=Quaternion.Slerp(Facing*Quaternion.Euler(82,0,0),Quaternion.LookRotation(launch),Raise);
        }
    }

    internal sealed partial class CrewSuit
    {
        // The held shaft sits in the gap between the padded thumb and index finger.
        private static readonly Vector3 Pinch=new(-.034f,-.143f,.024f);

        internal Vector3 ThrowDart(in DartPose pose,float time)
        {
            var facing=body.rotation;
            finish.SetVector("_SuitUp",body.up);
            Vector3 floor=body.parent.position-Vector3.up*StationView.EyeHeight;
            var breath=DeckMotion.Breathe(time);
            float moving=1-pose.Relax, raise=pose.Raise*moving;
            float stretch=pose.Swing*moving, sweep=pose.Follow*moving;
            float dip=.024f+.014f*pose.LookDown+.022f*stretch;
            body.localPosition=Vector3.down*(PlanetIce.EyeHeight+dip/body.parent.lossyScale.y);
            current.Left.Step(facing,dip/body.lossyScale.y,-.57f,0);
            current.Right.Step(facing,dip/body.lossyScale.y,.54f,0);
            float turn=pose.Aim.x*18*raise;
            float tilt=pose.Aim.y*18*raise;
            chest.rotation=facing*Quaternion.Euler(4+breath.x*.6f+6*pose.LookDown+11*stretch-4*pose.Pull,
                -8-13*raise+11*pose.Pull-11*stretch+turn*.6f,breath.z*.4f-3*pose.Pull+4*sweep);
            head.rotation=facing*Quaternion.Euler(-3+breath.x*.45f+32*pose.LookDown-tilt,
                turn+breath.y*.52f,breath.z*.3f-4*raise+3*stretch);

            var left=current.Left;
            var right=current.Right;
            // Left glove offers the dart tip-down. Transfer ownership only once
            // both gloves have met, then fold the supporting arm out of the way.
            Vector3 offer=new(-.032f,1.146f,.267f);
            var support=facing*Quaternion.Euler(-45,-8,49);
            var pinchLeft=new Vector3(-Pinch.x,Pinch.y,Pinch.z);
            Vector3 bottom=offer+Quaternion.Euler(82,0,0)*Vector3.forward*.087f;
            Vector3 leftGoal=Vector3.Lerp(bottom,new Vector3(-.185f,.998f,.226f),raise);
            left.BendArm(facing,floor+facing*leftGoal-support*pinchLeft,
                facing*new Vector3(-1,-.64f,-.69f),support);

            Vector3 rest=new(.293f,.764f,.118f);
            Vector3 ready=new(.21f+pose.Aim.x*.12f,1.469f+pose.Aim.y*.11f,.443f);
            ready+=new Vector3(.036f,.057f,-.157f)*pose.Pull;
            Vector3 target=Vector3.Lerp(rest,offer,pose.Take);
            target=Vector3.Lerp(target,ready,pose.Raise)+new Vector3(.123f,0,.071f)*Mathf.Sin(pose.Raise*Mathf.PI);
            target=Vector3.Lerp(target,pose.ReleaseGrip,pose.Swing);
            target+=new Vector3(-.056f,-.218f,.007f)*pose.Follow;
            target=Vector3.Lerp(target,rest,pose.Relax)+Vector3.forward*(.113f*Mathf.Sin(pose.Relax*Mathf.PI));
            var loose=Quaternion.Euler(-13,0,4);
            var hand=Quaternion.Slerp(loose,Quaternion.Euler(-15,0,-64),pose.Take);
            hand=Quaternion.Slerp(hand,Quaternion.Euler(-124-22*pose.Pull-tilt*.52f,turn,-11),pose.Raise);
            hand=Quaternion.Slerp(hand,Quaternion.Euler(-112+53*pose.Follow,turn,-9),pose.Swing);
            hand=facing*Quaternion.Slerp(hand,loose,pose.Relax);
            var elbow=Vector3.Lerp(new Vector3(.78f,-.47f,-.74f),new Vector3(.36f,-.91f,.68f),raise);
            elbow=Vector3.Lerp(elbow,new Vector3(.49f,-1,-.21f),stretch);
            right.BendArm(facing,floor+facing*target-hand*Pinch,facing*elbow,hand);

            var rightPoint=right.Hand.position+hand*Pinch;
            var leftPoint=left.Hand.position+support*pinchLeft-facing*(bottom-offer);
            return Vector3.Lerp(leftPoint,rightPoint,Mathf.InverseLerp(.93f,1,pose.Take));
        }
    }
}
