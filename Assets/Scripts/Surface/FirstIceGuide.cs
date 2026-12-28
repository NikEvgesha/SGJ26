using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    // One local teaching cue. It never sets player heading, tool aim or a
    // shared destination. Begin once per shift, not on network re-landings.
    internal sealed class FirstIceGuide
    {
        internal const float Duration=8;
        private float remaining,refresh;
        private Vector3 lastEye;
        private bool found;
        internal bool Active => remaining>0;
        internal bool Visible { get; private set; }
        internal Vector3 Point { get; private set; }
        internal float Turn { get; private set; }

        internal void Begin(int shift,int site,bool preview,bool trial)
        {
            Dismiss();
            if (shift==1 && site==0 && !preview && !trial) remaining=Duration;
        }

        internal void Dismiss()
        {
            remaining=refresh=0;
            Visible=found=false;
        }

        // Prefer the direction along the belt with a slight bias towards its
        // centre. Probe closer, then west if a crew mate has already cut east.
        internal static Vector3 Direction(Vector3 up,int probe)
        {
            var east=Vector3.Cross(Vector3.up,up).normalized;
            var inward=Vector3.Cross(up,east)*(up.y>0 ? -1 : 1);
            var along=((probe==2 ? -east : east)+inward*.32f).normalized;
            return (along-up*(probe==0 ? .7f : 1.1f)).normalized;
        }

        internal static bool TryFind(PlanetIce ice,Vector3 eye,Vector3 up,float reach,out Vector3 point)
        {
            if (ice.InBelt(up))
                for (int i=0;i<3;i++)
                    if (ice.Aim(eye,Direction(up,i),out point,out bool allowed,reach) && allowed)
                        return true;
            point=default;
            return false;
        }

        internal void Tick(PlanetIce ice,Vector3 eye,Vector3 up,Vector3 heading,float reach,float dt,bool playing)
        {
            Visible=false;
            if (!playing || !Active) return;
            remaining-=dt;
            if (!Active || !ice.InBelt(up)) return;
            refresh-=dt;
            if (refresh<=0 || (eye-lastEye).sqrMagnitude>.18f*.18f)
            {
                found=TryFind(ice,eye,up,reach,out var point);
                Point=point;
                lastEye=eye;
                refresh=.12f;
            }
            if (!found) return;
            var direction=Vector3.ProjectOnPlane(Point-eye,up);
            Turn=Vector3.SignedAngle(heading,direction,up);
            Visible=true;
        }
    }
}
