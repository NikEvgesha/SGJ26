using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    internal sealed partial class SurfaceGear
    {
        private int place=-1;
        private float progress,stepPhase,slide;
        internal bool AtSeat => place>=0 && place<StationSeats.All.Length;
        internal int SeatIndex => place;
        internal void LeaveFurniture() { place=-1; progress=0; Visible(false); }

        // The same station-space rig drives my close-up, nearby crew and spectators.
        // Only the seat and game state travel over the network.
        internal bool Furniture(int next,SuitStyle style,ClubView pieces,float dt)
        {
            if (next<0 && place<0) return false;
            if (next!=place && next>=0)
            {
                progress=stepPhase=slide=0;
                place=next;
            }
            bool darts=place>=DartPose.FirstPlace;
            bool hockey=!darts && place>=StationSeats.All.Length;
            if (next<0 && (hockey || darts || progress<=0))
            {
                place=-1;
                placed=false;
                return false;
            }
            placed=false;
            suit.Apply(style);
            if (darts)
            {
                int side=place-DartPose.FirstPlace;
                var pose=pieces.ThrowPose(side);
                root.localPosition=pose.Feet+Vector3.up*StationView.EyeHeight;
                root.localRotation=pose.Facing;
                var grip=suit.ThrowDart(pose,Time.unscaledTime);
                pieces.ShowDart(side,pose,root.parent.InverseTransformPoint(grip));
                return true;
            }
            progress=Mathf.MoveTowards(progress,next>=0?1:0,dt/(next>=0?.86f:.63f));
            float yaw,reach=0;
            Vector3 at,target=default;
            int guide=place;
            if (hockey)
            {
                int side=place-StationSeats.All.Length;
                guide=2+side;
                yaw=side*180;
                float sign=side==0?1:-1;
                target=pieces.Handle(side);
                float goal=Mathf.Clamp(target.x-.14f*sign,-.85f,.85f);
                float x=progress<=dt*1.2f?goal:Mathf.MoveTowards(root.localPosition.x,goal,dt*2.2f);
                float distance=Mathf.Abs(x-root.localPosition.x);
                stepPhase+=Mathf.Min(.1f,distance*1.74f);
                slide=Mathf.MoveTowards(slide,Mathf.Clamp01(distance/Mathf.Max(.001f,dt)),dt*9);
                at=new Vector3(x,StationSeats.Deck,ClubView.Ice.z-2.112f*sign);
                reach=1;
            }
            else
            {
                var seat=StationSeats.All[place];
                float bend=Mathf.Clamp01(DeckMotion.Lower(Mathf.Min(1,progress*1.35f)).x);
                yaw=seat.Yaw;
                Vector3 forward=Quaternion.Euler(0,yaw,0)*Vector3.forward;
                // Enter the stool from the open aisle. Keep both shins in front
                // of the cushion before bringing the hips over its centre.
                if (place<2)
                {
                    float approach=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.33f,.94f,bend));
                    at=seat.Base+forward*.119f-Vector3.right*(.687f*approach);
                }
                else if (place>=6)
                {
                    // Slide into the booth from the open end of the round table.
                    float side=place%2==0?-1:1;
                    at=seat.Base+(Vector3.right*(side*.32f)+forward*.37f)*(1-bend);
                }
                else at=seat.Base+forward*(.415f*(1-bend));
                if (place<2 && next>=0) reach=pieces.HandTarget(place,out target);
            }
            root.localPosition=at+Vector3.up*StationView.EyeHeight;
            root.localRotation=Quaternion.Euler(0,yaw,0);
            var hand=suit.AtFurniture(progress,place<2,hockey,stepPhase,slide,
                root.parent.TransformPoint(target),reach,Time.unscaledTime);
            if (reach>.65f) pieces.Grip(guide,root.parent.InverseTransformPoint(hand),target);
            return true;
        }
    }
}
