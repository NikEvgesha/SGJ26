using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;
using static UnityEngine.Mathf;

namespace LittlePlanet.PlanetSystem
{
    // One mesh for every age. Fork and petiole pivots keep the flower and leaf
    // attachments on the growing branches, including during network catch-up.
    internal sealed class GardenTreeView : IDisposable
    {
        private static readonly int Bloom=Shader.PropertyToID("_Bloom");
        private readonly Transform tree;
        private readonly Mesh mesh;
        private readonly Material paint;
        private float start,goal=-1,since;

        internal GardenTreeView(Transform parent)
        {
            tree=new GameObject("Lantern tree").transform;
            tree.SetParent(parent,false);
            tree.gameObject.SetActive(false);
            mesh=new Crown().Build();
            paint=new Material(Resources.Load<Shader>("GardenTree"));
            tree.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=tree.gameObject.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.sharedMaterial=paint;
        }

        internal void Show(Vector3 foot,float growth)
        {
            growth=Clamp01(growth);
            if (growth==goal) return;
            var up=foot.normalized;
            var forward=Vector3.Cross(Abs(up.y)<.95f ? Vector3.up : Vector3.right,up);
            tree.SetLocalPositionAndRotation(foot,Quaternion.LookRotation(forward,up));
            float now=Time.time;
            // Retarget from the current silhouette. A restored mature tree
            // starts fully open, a newly germinating shoot unfurls from the soil.
            start=goal<0 ? (growth<.08f ? -.092f : growth) : Lerp(start,goal,(now-since)*3.5f);
            since=now;
            goal=growth;
            paint.SetVector(Bloom,new Vector4(start,goal,now,3.5f));
            tree.gameObject.SetActive(true);
        }

        public void Dispose()
        {
            if (tree!=null)
            {
                tree.gameObject.SetActive(false);
                Object.Destroy(tree.gameObject);
            }
            if (mesh!=null) Object.Destroy(mesh);
            if (paint!=null) Object.Destroy(paint);
        }

        private sealed class Crown
        {
            private readonly List<Vector3> positions=new();
            private readonly List<Vector4> dyes=new(),forks=new(),pivots=new();
            private readonly List<int> triangles=new();
            private Vector4 fork,pivot;
            private static readonly Vector3 Y=Vector3.up;
            private static Vector3 Dir(float a) => new(Cos(a),0,Sin(a));
            private static Vector4 Anchor(Vector3 p,float delay) => new(p.x,p.y,p.z,delay);

            // u and v are surface coordinates for veins, petal edging and wood.
            private void Point(Vector3 p,float u,float v,int tissue,float hue)
            {
                positions.Add(p);
                dyes.Add(new Vector4(u,v,tissue,hue));
                forks.Add(fork);
                pivots.Add(pivot);
            }

            private void Stitch(int count,bool loop)
            {
                int first=positions.Count-count*2;
                for (int j=0;j<(loop ? count : count-1);j++)
                {
                    int a=first+j,b=first+(j+1)%count;
                    triangles.Add(a);triangles.Add(b);triangles.Add(a+count);
                    triangles.Add(a+count);triangles.Add(b);triangles.Add(b+count);
                }
            }

            private static Vector3 Arc(Vector3 a,Vector3 b,Vector3 c,Vector3 d,float t)
            {
                float u=1-t;
                return a*(u*u*u)+b*(3*u*u*t)+c*(3*u*t*t)+d*(t*t*t);
            }

            private void Stem(Vector3 a,Vector3 b,Vector3 c,Vector3 d,float baseR,float tipR,
                int rings,int sides,int tissue=0)
            {
                var axis=Vector3.right;
                for (int j=0;j<=rings;j++)
                {
                    float t=j/(float)rings;
                    var centre=Arc(a,b,c,d,t);
                    var tangent=(Arc(a,b,c,d,t+.001f)-Arc(a,b,c,d,t-.001f)).normalized;
                    axis=Vector3.ProjectOnPlane(axis,tangent);
                    if (axis.sqrMagnitude<.0001f) axis=Vector3.Cross(tangent,Vector3.forward);
                    axis.Normalize();
                    var side=Vector3.Cross(tangent,axis);
                    for (int k=0;k<sides;k++)
                    {
                        float angle=k*2*PI/sides;
                        float ridge=Cos(4*angle+4*t);
                        float radius=Lerp(baseR,tipR,t)*(1+.065f*ridge);
                        Point(centre+(axis*Cos(angle)+side*Sin(angle))*radius,t,ridge,tissue,.5f);
                    }
                    if (j>0) Stitch(sides,true);
                }
            }

            private void Leaf(Vector3 p,float angle,float reach,float lift,float width,float hue,float delay)
            {
                pivot=Anchor(p,delay);
                Vector3 dir=Dir(angle),side=Dir(angle+PI*.5f);
                for (int i=0;i<=10;i++)
                {
                    float t=i*.1f, arch=Sin(t*PI);
                    float w=width*Pow(Max(0,arch),.74f)*(.8f+.45f*t)+.001f;
                    var centre=p+dir*(reach*t)+Y*(lift*t+reach*.34f*arch)+side*(.14f*reach*t*t);
                    for (int j=-3;j<=3;j++)
                    {
                        float u=j/3f;
                        float curl=Abs(u)*.3f+u*(.19f*Sin(t*4+angle))+.052f*Cos(5*PI*t)*u*u;
                        Point(centre+w*(side*u+Y*curl),t,u,1,hue);
                    }
                    if (i>0) Stitch(7,false);
                }
            }

            private void Rosette(Vector3 p,float angle,float size,float delay)
            {
                for (int i=0;i<8;i++)
                {
                    float t=i/7f;
                    // The central sprout starts with just three spreading blades
                    // and a furled upright one. The rest follow the first fork.
                    float start=delay<0 && i>=3 && i!=7 ? .04f*(i-2) : delay+.115f*t;
                    Leaf(p,angle+i*2.4f,size*(1-.61f*t),size*(-.29f+1.39f*t),
                        size*(.265f-.068f*t),t,start);
                }
            }

            private void Lantern(Vector3 p,float size,float delay)
            {
                pivot=Anchor(p,delay);
                for (int i=0;i<7;i++)
                {
                    float angle=i*(2*PI/7);
                    for (int j=0;j<=8;j++)
                    {
                        float t=j/8f;
                        float r=size*(.04f+.73f*Pow(t,1.31f)+.21f*Pow(t,6));
                        for (int k=-3;k<=3;k++)
                        {
                            float u=k/3f;
                            var dir=Dir(angle+u*.492f+.24f*t);
                            float h=size*t*(1.1f-.19f*u*u+.06f*Sin(angle*3));
                            Point(p+dir*(r*(1-.12f*u*u))-Y*h,t,u,2,(i%3)*.5f);
                        }
                        if (j>0) Stitch(7,false);
                    }
                    var end=p+size*(Dir(angle)*.36f-Y*(1.34f+.14f*Cos(3*angle)));
                    Stem(p,p-Y*(.42f*size),end+Y*(.3f*size),end,.004f,.002f,5,5,3);
                    Bud(end,.084f*size);
                }
                Bud(p-Y*(.902f*size),size*.248f);
            }

            private void Bud(Vector3 p,float radius)
            {
                for (int i=0;i<=6;i++)
                {
                    float a=PI*(i/6f-.5f);
                    for (int j=0;j<10;j++)
                        Point(p+radius*(Dir(2*PI*j/10)*Cos(a)+Y*Sin(a)*1.31f),i/6f,0,4,0);
                    if (i>0) Stitch(10,true);
                }
            }

            internal Mesh Build()
            {
                fork=pivot=Anchor(default,-1);
                var basePoint=-Y*.076f;
                var bend=new Vector3(.163f,.446f,-.126f);
                var shoulder=new Vector3(-.254f,.826f,.077f);
                var top=new Vector3(.032f,1.287f,.026f);
                Stem(basePoint,bend,shoulder,top,.081f,.014f,24,16);
                for (int i=0;i<6;i++)
                {
                    var r=Dir(i*PI/3);
                    Stem(Y*.129f,r*.08f+Y*.022f,r*.143f+Y*.037f,r*.224f-Y*.069f,.037f,.006f,8,8);
                }
                Rosette(top,.11f,.331f,-.57f);
                for (int i=0;i<5;i++)
                {
                    float angle=i*2.4f+.28f;
                    var r=Dir(angle);
                    var side=Dir(angle+PI*.5f);
                    var a=Arc(basePoint,bend,shoulder,top,.346f+.096f*i);
                    var b=a+r*.142f+Y*.13f;
                    var tip=r*(.357f-.022f*i)+Y*(.799f+.103f*i);
                    var c=tip+side*.121f-Y*.127f;
                    float delay=.057f*i;
                    fork=Anchor(a,delay);
                    pivot=Anchor(a,-1);
                    Stem(a,b,c,tip,.039f-.002f*i,.012f,12,10);
                    // Keep a gap between the two lowest leaves for the stalk.
                    Rosette(tip,angle-1.045f,.253f+.011f*(i%3),delay+.173f);
                    if (i>=3) continue;
                    var neck=Arc(a,b,c,tip,.825f);
                    var bud=tip+r*.154f+side*.04f-Y*.031f;
                    pivot=Anchor(neck,.512f);
                    Stem(neck,neck+Y*.136f,bud+Y*.098f,bud,.011f,.006f,12,8,5);
                    // The stalk reaches its tip before the first petals unfurl.
                    Lantern(bud,.128f-.006f*i,.744f+.018f*i);
                }
                var mesh=new Mesh { name="Lantern tree · branching canopy" };
                mesh.SetVertices(positions);
                mesh.SetUVs(0,dyes);
                mesh.SetUVs(1,forks);
                mesh.SetUVs(2,pivots);
                mesh.SetTriangles(triangles,0);
                mesh.RecalculateNormals();
                mesh.bounds=new Bounds(Y*.794f,new Vector3(1.54f,1.88f,1.54f));
                return mesh;
            }
        }
    }
}
