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
            PaintHull();
            // Everyone sees the same landmarks in planet space, independent of spawn slot.
            Vector3 up=planet.Landing;
            Vector3 forward=Vector3.Cross(Vector3.up,up).normalized;
            if (forward.sqrMagnitude<.1f) forward=Vector3.forward;
            Vector3 right=Vector3.Cross(up,forward);
            Exterior();
            var orbit=BakeVisual("Orbital station exterior");
            orbit.localPosition=up*(planet.Radius+99)+forward*270-right*108;
            orbit.localRotation=Quaternion.LookRotation(-orbit.localPosition,up)*Quaternion.Euler(0,0,-12);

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

        private void Exterior()
        {
            // Observation deck, panoramic windows and a vacant docking collar.
            Part(steel,Vector3.zero,new(17,8,14));
            Part(glass,new(0,0,7),new(15,6,.45f));
            Part(cyan,new(0,.1f,7.3f),new(13,2.4f,.24f));
            for (int i=-2;i<=2;i++) Part(slate,new(2.55f*i,0,7.55f),new(.42f,5,.36f));
            Part(white,new(0,4,0),new(18,1.15f,15));
            Part(white,new(0,-4,0),new(18,1.15f,15));
            Part(amber,new(0,-3.15f,6.8f),new(17,.68f,1.5f));
            Part(steel,new(0,0,-10),new(10,6,7));
            Part(white,new(0,-6,0),new(6,1.6f,6),default,PrimitiveType.Cylinder);
            Part(gold,new(0,-7.3f,0),new(6.2f,.25f,6.2f),default,PrimitiveType.Cylinder);
            Part(slate,new(0,-7.8f,0),new(4.6f,.46f,4.6f),default,PrimitiveType.Cylinder);
            Part(white,new(0,8,0),new(.52f,8,.52f));
            Part(white,new(0,10,0),new(5,.46f,1));
            Part(gold,new(0,12.3f,0),Vector3.one);
            var cells=Finish(0x244d91,.95f);
            foreach (int side in Sides)
            {
                Part(white,new(side*8,0,7),new(.95f,8,1.4f),new(0,0,side*12));
                Part(steel,new(side*22,0,-1),new(29,1.45f,1.45f));
                Part(white,new(side*11,0,-1),new(5.5f,4,5));
                Part(amber,new(side*12.7f,0,-1),new(.83f,4.2f,5.2f));
                Part(strip,new(side*36,0,-1),new(.95f,.95f,1.6f));
                // Two banks of segmented solar panels either side of the truss.
                foreach (int row in Sides)
                {
                    Part(white,new(side*25,row*5,-1),new(20,8.35f,.48f));
                    for (int i=0;i<5;i++)
                    {
                        float x=side*(17+4*i);
                        Part(cells,new(x,row*5,-1),new(3.55f,7.6f,.65f));
                        Part(steel,new(x,row*5,-1),new(3.6f,.28f,.8f));
                    }
                }
            }
        }
    }
}
