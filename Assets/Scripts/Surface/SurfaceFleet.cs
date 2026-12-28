using System.Collections.Generic;
using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    // A pair of local survey craft represents the team's fleets. Only the
    // end-of-shift simulation changes the terrain and credits the crew.
    internal sealed class SurfaceFleet : StationModel
    {
        private readonly Planet planet;
        private Material enamel;
        private Mesh impeller;
        private Drone heater, seeder;

        private sealed class Drone
        {
            internal Transform hull, left, right, camera;
            internal int site=-1;
            internal float clearance, height, sample;
        }

        internal SurfaceFleet(Planet p) : base(p.transform) => planet=p;

        internal void Tick(ExpeditionLink link,Vector3 feet)
        {
            float time=link.Duration-link.Remaining;
            Fly(ref heater,link.Lab.Level(Research.ThermalFleet)>0,false,time,feet);
            Fly(ref seeder,link.Lab.Level(Research.SeederFleet)>0,true,time,feet);
        }

        private void Fly(ref Drone d,bool bought,bool seeds,float t,Vector3 feet)
        {
            if (!bought)
            {
                if (d!=null && d.hull.gameObject.activeSelf) d.hull.gameObject.SetActive(false);
                return;
            }
            d??=Build(seeds);
            if (!d.hull.gameObject.activeSelf) d.hull.gameObject.SetActive(true);

            // Sweep opposite sides of the arriving crew's view. Both clocks
            // are tied to the shift, without any additional network messages.
            int site=planet.LandingIndex;
            var up=planet.Landing;
            var forward=planet.Sites.Look(site);
            var right=Vector3.Cross(up,forward);
            float side=seeds ? 1 : -1;
            float phase=seeds ? .57f*t+.95f : .66f*t;
            var offset=right*(side*(4.65f+1.25f*Mathf.Sin(phase)))+
                forward*(10.6f+1.8f*Mathf.Cos(phase));
            var axis=(up*planet.Radius+offset).normalized;
            float dt=Time.deltaTime;
            bool jump=d.site!=site || t<d.sample-.25f;
            if (jump || t>=d.sample)
            {
                // The laser-cut ice, exposed rock and water can all have
                // different radii. Anticipate the terrain ahead of the craft.
                var ahead=(axis*planet.Radius+side*right*Mathf.Cos(phase)-forward*Mathf.Sin(phase)).normalized;
                float h=Mathf.Max(planet.Ice.Ground(axis),planet.Ice.Ground(ahead));
                d.clearance=Mathf.Max(h,planet.CurrentWaterRadius)+3.35f;
                d.sample=t+.13f;
                d.site=site;
            }
            float distance=(feet.normalized-axis).magnitude*planet.Radius;
            float target=d.clearance+Mathf.Clamp01((4-distance)*.5f);
            d.height=jump ? target : Mathf.Max(d.clearance-.5f,Mathf.MoveTowards(d.height,target,dt*1.65f));
            d.hull.localPosition=axis*(d.height+.12f*Mathf.Sin(2.8f*t+phase));
            var gaze=Vector3.ProjectOnPlane(-offset,axis);
            d.hull.localRotation=Quaternion.LookRotation(gaze,axis)*
                Quaternion.Euler(4+3*Mathf.Sin(phase),14*Mathf.Sin(.9f*t+side),side*6*Mathf.Cos(phase));
            d.left.localRotation=Quaternion.Euler(0,1240*t,0);
            d.right.localRotation=Quaternion.Euler(0,-1240*t,0);
            d.camera.localRotation=Quaternion.Euler(48+25*Mathf.Sin(t*1.8f+side),0,0);
        }

        private static readonly Color32 Cream=new(247,225,192,255), Seal=new(28,46,56,255),
            Brass=new(201,155,95,255), Silver=new(160,180,184,255), Blue=new(52,194,246,255);
        private const int Glow=1, Steel=2, Glass=3;
        private const float Arm=.485f;

        private Drone Build(bool seeds)
        {
            if (enamel==null)
            {
                enamel=Own(new Material(Resources.Load<Shader>("HabitatPaint")));
                enamel.SetFloat("_Site",1);
                impeller=Own(Rotor());
            }
            var paint=seeds ? new Color32(14,161,138,255) : new Color32(245,84,23,255);
            var signal=seeds ? new Color32(108,229,40,255) : new Color32(255,131,26,255);
            var b=new Lathe();
            // Rounded pressure shell, rubber belt and photovoltaic visor.
            b.Start(Vector3.zero,Quaternion.identity,1.18f);
            b.Ring(0,-.165f);
            b.Ring(.16f,-.159f,Seal);
            b.Ring(.219f,-.131f,paint);
            b.Ring(.247f,-.093f,Cream);
            b.Ring(.251f,-.061f,Cream);
            b.Ring(.244f,-.048f,Seal);
            b.Ring(.26f,.007f,Seal,Glass);
            b.Ring(.25f,.066f,Seal,Glass);
            b.Ring(.255f,.076f,Silver,Steel);
            b.Ring(.242f,.118f,paint);
            b.Ring(.185f,.163f,Cream);
            b.Ring(.096f,.182f,Cream);
            b.Ring(.091f,.198f,Seal);
            b.Ring(.075f,.21f,paint);
            b.Ring(.057f,.21f,Seal);
            b.Ring(.048f,.225f,signal,Glow);
            b.Ring(0,.233f,signal,Glow);

            for (int s=-1;s<=1;s+=2)
            {
                // Load-bearing spar and two ducts with contrasting intake
                // lips. The hubs sit on the spars, just below each fan.
                b.Start(new Vector3(0,-.025f,0),Quaternion.Euler(0,0,-90*s),1.3f,12);
                b.Ring(.049f,.18f);
                b.Ring(.049f,.27f,Seal);
                b.Ring(.046f,.31f,Brass,Steel);
                b.Ring(.026f,Arm,Seal);

                b.Start(new Vector3(s*Arm,0,0),Quaternion.identity);
                b.Ring(.178f,-.056f);
                b.Ring(.206f,-.056f,Silver,Steel);
                b.Ring(.221f,-.038f,paint);
                b.Ring(.225f,.008f,paint);
                b.Ring(.223f,.02f,signal,Glow);
                b.Ring(.218f,.056f,Cream);
                b.Ring(.202f,.068f,Cream);
                b.Ring(.179f,.068f,paint);
                b.Ring(.172f,.052f,Seal);
                b.Ring(.172f,-.034f,Seal);
                b.Ring(.178f,-.056f,Blue,Glow);
                b.Ring(0,-.068f);
                b.Ring(.033f,-.062f,Blue,Glow);
                b.Ring(.045f,-.045f,Seal);
                b.Ring(.043f,.015f,Silver,Steel);

                // The seeder carries paired lime seed capsules. The heater
                // has finned copper heat exchangers in the same sockets.
                b.Start(new Vector3(.136f*s,0,-.188f),Quaternion.identity,1,16);
                b.Ring(0,-.148f);
                b.Ring(.064f,-.145f,Seal);
                b.Ring(.072f,-.116f,Silver,Steel);
                b.Ring(.071f,.12f,seeds ? signal : Brass,seeds ? Glow : Steel);
                b.Ring(.062f,.156f,paint);
                b.Ring(0,.164f,Seal);
                if (!seeds)
                    for (int i=-2;i<=2;i++)
                    {
                        b.Ring(.07f,.042f*i-.01f);
                        b.Ring(.083f,.042f*i-.006f,Seal);
                        b.Ring(.083f,.042f*i+.006f,Silver,Steel);
                        b.Ring(.07f,.042f*i+.01f,Seal);
                    }
                b.Start(new Vector3(s*.143f,-.183f,.099f),Quaternion.Euler(0,0,-s*90),1,16);
                b.Ring(.042f,-.083f);
                b.Ring(.053f,-.02f,Seal);
                b.Ring(.047f,.018f,Cream);
                b.Ring(0,.023f,Brass,Steel);
            }
            var hull=Render(Own(b.Finish(seeds ? "Seeder scout" : "Thermal scout")),enamel);
            Own(hull.gameObject);
            Transform Attach(Mesh mesh,Vector3 p)
            {
                var tr=Render(mesh,enamel);
                tr.SetParent(hull,false);
                tr.localPosition=p;
                return tr;
            }

            // Pitching optical head between the two trunnions.
            b=new Lathe();
            b.Start(Vector3.zero,Quaternion.Euler(90,0,0));
            b.Ring(0,-.102f);
            b.Ring(.073f,-.077f,Seal);
            b.Ring(.106f,-.028f,paint);
            b.Ring(.106f,.025f,paint);
            b.Ring(.089f,.069f,Cream);
            b.Ring(.084f,.085f,Seal);
            b.Ring(.063f,.085f,signal,Glow);
            b.Ring(.058f,.096f,Silver,Steel);
            b.Ring(.05f,.095f,Seal);
            b.Ring(.038f,.108f,Seal,Glass);
            b.Ring(.021f,.114f,Seal,Glass);
            b.Ring(0,.116f,signal,Glow);
            var sensor=Own(b.Finish("Survey optics"));
            return new Drone{
                hull=hull, camera=Attach(sensor,new Vector3(0,-.183f,.099f)),
                left=Attach(impeller,new Vector3(-Arm,.018f,0)),right=Attach(impeller,new Vector3(Arm,.018f,0))
            };
        }

        private static Mesh Rotor()
        {
            var b=new Lathe();
            b.Start(Vector3.zero,Quaternion.identity,1,16);
            b.Ring(0,-.01f);
            b.Ring(.04f,-.01f,Seal);
            b.Ring(.039f,.014f,Brass,Steel);
            b.Ring(.027f,.026f,Silver,Steel);
            b.Ring(0,.03f,Cream);
            for (int i=0;i<6;i++)
            {
                b.Start(Vector3.zero,Quaternion.Euler(0,60*i,0)*Quaternion.Euler(0,0,90),3,6);
                b.Ring(.005f,.03f);
                b.Ring(.008f,.13f,Seal,Steel);
                b.Ring(.007f,.15f,Cream);
                b.Ring(0,.164f,Seal);
            }
            return b.Finish("Ducted fan");
        }

        // Revolve the hull and its fittings into a single draw per rigid
        // part. HabitatPaint uses vertex sRGB and the same finish IDs as FBX.
        private sealed class Lathe
        {
            private readonly List<Vector3> vertices=new(), normals=new();
            private readonly List<Vector2> uv=new();
            private readonly List<Color32> colors=new();
            private readonly List<int> indices=new();
            private Vector3 center;
            private Quaternion rotation;
            private float stretch,r,y;
            private int sides;

            internal void Start(Vector3 position,Quaternion orientation,float depth=1,int count=32)
            {
                center=position;
                rotation=orientation;
                stretch=depth;
                sides=count;
            }
            internal void Ring(float radius,float height) { r=radius; y=height; }
            internal void Ring(float radius,float height,Color32 color,int finish=0)
            {
                int first=vertices.Count;
                for (int i=0;i<sides;i++)
                {
                    float a=i*(2*Mathf.PI/sides), x=Mathf.Sin(a), z=Mathf.Cos(a);
                    var normal=rotation*new Vector3(x*(height-y),r-radius,z*(height-y)/stretch).normalized;
                    for (int k=0;k<2;k++)
                    {
                        float size=k==0 ? r : radius;
                        vertices.Add(center+rotation*new Vector3(x*size,k==0 ? y : height,z*size*stretch));
                        normals.Add(normal);
                        colors.Add(color);
                        uv.Add(new Vector2(finish/16f,1));
                    }
                    int j=first+2*i,next=first+2*((i+1)%sides);
                    if (r>0) { indices.Add(j); indices.Add(next); indices.Add(j+1); }
                    if (radius>0) { indices.Add(next); indices.Add(next+1); indices.Add(j+1); }
                }
                Ring(radius,height);
            }
            internal Mesh Finish(string name)
            {
                var mesh=new Mesh{name=name};
                mesh.SetVertices(vertices);
                mesh.SetNormals(normals);
                mesh.SetColors(colors);
                mesh.SetUVs(0,uv);
                mesh.SetTriangles(indices,0);
                mesh.UploadMeshData(true);
                return mesh;
            }
        }
    }
}
