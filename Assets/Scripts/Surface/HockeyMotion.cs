using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    // The host and the display copy use the same short physics steps. Match
    // state (goals, serves, timeout and winner) belongs only to ClubMatch.
    internal sealed class HockeyMotion
    {
        internal const int Bytes=6*2*sizeof(float);
        internal readonly Vector2[] Handles=new Vector2[2], Targets=new Vector2[2];
        internal Vector2 Puck,Velocity;

        private void HitHandle(int side,float dt,bool bot)
        {
            Vector2 goal=Targets[side];
            goal.x=Mathf.Clamp(goal.x,-.82f,.82f);
            goal.y=side==0 ? Mathf.Clamp(goal.y,-1.565f,-.13f) : Mathf.Clamp(goal.y,.13f,1.565f);
            var prev=Handles[side];
            Vector2 handle=Handles[side]=Vector2.MoveTowards(prev,goal,dt*(bot && side==1 ? 2.3f : 5.6f));
            var d=Puck-handle;
            if (d.sqrMagnitude>=.205f*.205f) return;
            var n=d.sqrMagnitude<1e-8f ? Vector2.right : d.normalized;
            Puck=handle+n*.205f;
            float speed=Vector2.Dot(Velocity-(handle-prev)/dt,n);
            if (speed<0) Velocity=Vector2.ClampMagnitude(Velocity-1.87f*speed*n,6.6f);
        }

        // Small deterministic integration steps prevent tunnelling through a moving striker.
        internal int Step(float dt,bool bot)
        {
            if (bot)
                Targets[1]=Puck.y>0 ? new Vector2(Puck.x,Puck.y-.15f) : new Vector2(Puck.x*.6f,1.33f);
            Puck+=Velocity*dt;
            for (int s=0;s<2;s++) HitHandle(s,dt,bot);
            Velocity*=1-.12f*dt;
            if (Mathf.Abs(Puck.x)>.88f)
            {
                Puck.x=Mathf.Sign(Puck.x)*.88f;
                Velocity.x=-Mathf.Sign(Puck.x)*Mathf.Abs(Velocity.x)*.96f;
            }
            if (Mathf.Abs(Puck.y)>1.62f)
            {
                if (Mathf.Abs(Puck.x)<.23f) return Puck.y>0?0:1;
                Puck.y=Mathf.Sign(Puck.y)*1.62f;
                Velocity.y=-Mathf.Sign(Puck.y)*Mathf.Abs(Velocity.y)*.96f;
            }
            return -1;
        }

        internal static int Steps(float seconds) => Mathf.CeilToInt(seconds*180);

        // Restart from the last complete packet on every frame. Never feed a
        // projected contact back into the simulation or past a confirmed goal.
        internal void Project(HockeyMotion source,float seconds,bool bot)
        {
            Puck=source.Puck;
            Velocity=source.Velocity;
            for (int i=0;i<2;i++)
            {
                Handles[i]=source.Handles[i];
                Targets[i]=source.Targets[i];
            }
            float dt=Mathf.Clamp(seconds,0,.08f);
            int n=Steps(dt);
            for (int i=0;i<n;i++)
            {
                if (Step(dt/n,bot)<0) continue;
                Puck.y=Mathf.Sign(Puck.y)*1.62f;
                break;
            }
        }
    }
}
