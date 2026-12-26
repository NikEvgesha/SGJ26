using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    internal sealed class SurfaceLandmarks : StationModel
    {
        private readonly Planet planet;
        private readonly Transform shuttle;
        private readonly Vector3 padUp;
        private float nextCheck;
        private double lastRemoved=-1;

        internal SurfaceLandmarks(Planet planet) : base(planet.transform)
        {
            this.planet=planet;
            // Everyone sees the same landmarks in planet space, independent of spawn slot.
            Vector3 up=planet.Landing;
            Vector3 forward=Vector3.Cross(Vector3.up,up).normalized;
            if (forward.sqrMagnitude<.1f) forward=Vector3.forward;
            Vector3 right=Vector3.Cross(up,forward);
            var orbit=Habitat("HabitatHull",false);
            orbit.localScale=Vector3.one*1.7f;
            orbit.localPosition=up*(planet.Radius+75)+forward*270-right*108;
            orbit.localRotation=Quaternion.LookRotation(-orbit.localPosition,up)*Quaternion.Euler(0,180,-12);

            shuttle=CreateShuttle();
            shuttle.name="Landed shuttle";
            padUp=(up*planet.Radius+forward*5.7f+right*3.1f).normalized;
            shuttle.localScale=Vector3.one/StationView.SuitScale;
            shuttle.localRotation=Quaternion.LookRotation(Vector3.ProjectOnPlane(-right-.56f*forward,padUp),padUp);
        }

        // Follow the remaining ice under the landing struts without a rigid body.
        internal void PlaceShuttle(bool force=false)
        {
            double removed=planet.Ice.Volume.Removed;
            if (!force && (Time.unscaledTime<nextCheck || removed==lastRemoved)) return;
            nextCheck=Time.unscaledTime+.25f;
            lastRemoved=removed;
            float ground=0;
            foreach (int side in Sides)
            foreach (int end in Sides)
            {
                Vector3 leg=shuttle.localRotation*new Vector3(side*1.28f,0,end*1.49f)*shuttle.localScale.x;
                var normal=(padUp*planet.Radius+leg).normalized;
                ground=Mathf.Max(ground,planet.Ice.Ground(normal)*Vector3.Dot(normal,padUp));
            }
            shuttle.localPosition=padUp*ground;
            planet.Ice.Volume.PlaceShuttleShadow(shuttle.localPosition,shuttle.localRotation*Vector3.forward);
        }

        private static readonly int[] Sides={-1,1};

    }
}
