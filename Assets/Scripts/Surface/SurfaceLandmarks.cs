using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    internal sealed class SurfaceLandmarks : StationModel
    {
        private readonly Planet planet;
        private readonly Transform shuttle,orbit;
        private Vector3 padUp;
        private float nextCheck;
        private double lastRemoved=-1;

        internal Vector3 Pad => shuttle.localPosition;
        internal static Vector3 PadNormal(Planet planet) => LandingSites.PadNormal(
            planet.Landing,planet.Sites.Forward(planet.LandingIndex),planet.Radius);

        internal SurfaceLandmarks(Planet planet) : base(planet.transform)
        {
            this.planet=planet;
            orbit=Habitat("HabitatHull",false);
            orbit.localScale=Vector3.one*1.7f;
            shuttle=CreateShuttle();
            shuttle.name="Landed shuttle";
            shuttle.localScale=Vector3.one/StationView.SuitScale;
        }

        // Relocate the existing models and their shadow without a scene reload.
        internal void MoveTo(int site)
        {
            planet.LandingIndex=site;
            Vector3 up=planet.Landing, forward=planet.Sites.Forward(site);
            Vector3 right=Vector3.Cross(up,forward);
            orbit.localPosition=up*(planet.Radius+75)+forward*270-right*108;
            orbit.localRotation=Quaternion.LookRotation(-orbit.localPosition,up)*Quaternion.Euler(0,180,-12);
            padUp=PadNormal(planet);
            shuttle.localRotation=LandingSites.PadRotation(up,forward,padUp);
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
                Vector3 leg=LandingSites.Leg(shuttle.localRotation,side,end);
                var normal=(padUp*planet.Radius+leg).normalized;
                ground=Mathf.Max(ground,planet.Ice.Ground(normal)*Vector3.Dot(normal,padUp));
            }
            shuttle.localPosition=padUp*ground;
            planet.Ice.Volume.PlaceShuttleShadow(shuttle.localPosition,shuttle.localRotation*Vector3.forward);
        }

        private static readonly int[] Sides={-1,1};

    }
}
