using System.Collections.Generic;
using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    internal sealed partial class PlanetIce
    {
        internal const float EyeHeight=.86f;
        internal const float CrouchDrop=.18f;
        private const float BodyRadius=.18f, BodyHeight=1.04f, Step=.18f;
        private readonly RaycastHit[] supports=new RaycastHit[24];
        internal IceVolume Volume { get; }
        internal bool InBelt(Vector3 position) => Volume.OpenWorld || Mathf.Abs(position.normalized.y)<=latitudeLimit;

        private float Bed(Vector3 up)
        {
            float outer=planet.Radius*3;
            var tr=planet.transform;
            var ray=new Ray(tr.TransformPoint(up*outer),-tr.TransformDirection(up));
            if (!picker.Raycast(ray,out var hit,outer)) return planet.Radius;
            return tr.InverseTransformPoint(hit.point).magnitude;
        }

        // The ball follows the local floor, including inside caves. A centre
        // ray fits the narrow track better than the player's two-foot support.
        internal Vector3 SnowFloor(Vector3 up,float feet)
        {
            var tr=planet.transform;
            float top=feet+.68f;
            if (Physics.Raycast(tr.TransformPoint(up*top),-tr.TransformDirection(up),out var hit,
                thickness+1.6f,IceVolume.Mask,QueryTriggerInteraction.Ignore))
                return up*(top-hit.distance);
            return up*Bed(up);
        }

        // Only landing searches from above the mantle. A cave walker must find
        // support from the feet, never from outside the roof.
        internal float Ground(Vector3 up)
        {
            float bed=Bed(up);
            // Descend onto the first contact, including steep lips of old cuts.
            // Filtering by walkable slope here can spawn the capsule inside a wall.
            float start=bed+thickness+BodyHeight;
            float y=Support(up,start,bed,true);
            while (y<start && !CanStand(up,y)) y+=.04f;
            return y;
        }

        // A late joiner should see a host in a tunnel from inside the tunnel.
        // Test the floor at their level before falling back to the outer surface.
        internal bool TryLandBeside(SurfacePose host,Vector3 up,out float feet)
        {
            feet=Support(up,host.height+Step,Bed(up));
            if (Mathf.Abs(feet-host.height)>.45f || !CanStand(up,feet)) return false;
            var tr=planet.transform;
            return !Physics.Linecast(tr.TransformPoint(host.Eye),tr.TransformPoint(up*(feet+EyeHeight)),
                IceVolume.Mask,QueryTriggerInteraction.Ignore);
        }

        private float Support(Vector3 up,float feet,float bed,bool landing=false)
        {
            if (feet<=bed) return bed;
            var tr=planet.transform;
            Vector3 normal=tr.TransformDirection(up);
            Vector3 start=tr.TransformPoint(up*(feet+BodyRadius));
            int count=Physics.SphereCastNonAlloc(start,BodyRadius,-normal,supports,feet-bed+.02f,
                IceVolume.Mask,QueryTriggerInteraction.Ignore);
            float best=bed;
            for (int i=0;i<count;i++)
            {
                var hit=supports[i];
                if (hit.distance>0 && (landing || Vector3.Dot(hit.normal,normal)>.46f))
                    best=Mathf.Max(best,feet-hit.distance);
            }
            // A rim or a wall can be the first sphere contact on a mesh, masking
            // the floor on that same collider. Probe straight down between the boots.
            if (best==bed && Physics.Raycast(tr.TransformPoint(up*feet),-normal,out var floor,
                feet-bed,IceVolume.Mask,QueryTriggerInteraction.Ignore))
                best=Mathf.Max(best,feet-floor.distance);
            return best;
        }

        internal bool CanStand(Vector3 up,float feet,float crouch=0)
        {
            var tr=planet.transform;
            return !Physics.CheckCapsule(tr.TransformPoint(up*(feet+BodyRadius+.024f)),
                tr.TransformPoint(up*(feet+BodyHeight-BodyRadius-CrouchDrop*crouch)),BodyRadius,
                IceVolume.Mask,QueryTriggerInteraction.Ignore);
        }

        internal float Move(ref Vector3 up,float feet,Vector3 displacement,float dt,ref float falling,bool jump,float crouch=0)
        {
            int steps=Mathf.Max(1,Mathf.CeilToInt(displacement.magnitude/.075f));
            for (int i=0;i<steps;i++)
            {
                var next=(up*feet+displacement/steps).normalized;
                float bed=Bed(next);
                if (bed>feet+Step) break;
                float floor=Support(next,feet+Step,bed);
                float y=Mathf.Max(feet,floor);
                if (!CanStand(next,y,crouch))
                {
                    if (displacement.sqrMagnitude==0 || !CanStand(next,feet+Step,crouch)) break;
                    y=feet+Step;
                }
                up=next;
                feet=y;
            }
            float support=Support(up,feet+.035f,Bed(up));
            // Sweep the head so even a one-cell roof can stop the ascent.
            if (jump && falling==0 && (feet<=support+.025f || !CanStand(up,feet-.03f,crouch))) falling=-7;
            float drop=dt*(falling+5*dt);
            falling=Mathf.Min(7,falling+dt*10);
            if (drop<0)
            {
                var tr=planet.transform;
                var head=tr.TransformPoint(up*(feet+BodyHeight-BodyRadius-CrouchDrop*crouch));
                if (Physics.SphereCast(head,BodyRadius,tr.TransformDirection(up),out var hit,
                    .01f-drop,IceVolume.Mask,QueryTriggerInteraction.Ignore))
                {
                    drop=-Mathf.Max(0,hit.distance-.01f);
                    falling=0;
                }
            }
            float height=Mathf.Max(support,feet-drop);
            if (height<=support+.001f) falling=0;
            // The step above checks horizontal travel only. Validate vertical
            // travel too, even if a steep triangle gave no walkable normal.
            // Stop at the last clear position, never snap to a cave's roof.
            if (Mathf.Abs(height-feet)<.0001f) return height;
            int slices=Mathf.CeilToInt(Mathf.Abs(height-feet)/BodyRadius);
            float clear=feet;
            for (int i=1;i<=slices;i++)
            {
                float next=Mathf.Lerp(feet,height,(float)i/slices);
                if (!CanStand(up,next,crouch))
                {
                    for (int n=0;n<6;n++)
                    {
                        float mid=(clear+next)*.5f;
                        if (CanStand(up,mid,crouch)) clear=mid;
                        else next=mid;
                    }
                    falling=0;
                    return clear;
                }
                clear=next;
            }
            return height;
        }

        internal bool Aim(Vector3 eye,Vector3 look,out Vector3 contact,out bool allowed,float reach)
        {
            var tr=planet.transform;
            var ray=new Ray(tr.TransformPoint(eye),tr.TransformDirection(look));
            bool ice=Physics.Raycast(ray,out var hit,reach,IceVolume.Mask,QueryTriggerInteraction.Ignore);
            allowed=false;
            contact=eye+look*reach;
            if (picker.Raycast(ray,out var floor,ice ? hit.distance : reach))
            {
                contact=tr.InverseTransformPoint(floor.point);
                return false;
            }
            if (!ice) return false;
            contact=tr.InverseTransformPoint(hit.point);
            allowed=InBelt(contact);
            return true;
        }

        internal double Thaw(Vector3 point,Vector3 look,float dt,HashSet<int> changed,HeatTool tool)
        {
            // The barrel sits below eye level. Bias horizontal cuts down to
            // clear boot space, otherwise each new cut raises the tunnel floor.
            Vector3 radial=point.normalized;
            float slope=Vector3.Dot(look,radial);
            point-=radial*(Mathf.Min(.24f,tool.Radius*.3f)*(1-slope*slope));
            // On a rising bed a level ray may meet the wall near the floor.
            // Keep headroom there, fading the assist out when aiming down.
            if (tool.Radius>=.59f && Mathf.Abs(slope)<.18f)
            {
                float lift=Bed(radial)+.59f-point.magnitude;
                float assist=Mathf.InverseLerp(.18f,.05f,Mathf.Abs(slope));
                point+=radial*(Mathf.Clamp(lift,0,.65f)*assist);
            }
            if (!Volume.Carve(point,dt*2*tool.Power/seconds,changed,out var melted,tool.Radius) || melted<=0) return 0;
            planet.SetEquatorMelt(Volume.MeltFraction);
            return melted;
        }
    }
}
