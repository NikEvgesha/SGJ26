using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;
using Kind=LittlePlanet.PlanetSystem.SurfaceBiome.Kind;

namespace LittlePlanet.PlanetSystem
{
    // Restored terrain uses one flag per authored tile. Distant fields stay in
    // the existing ground mesh. Only the camera neighbourhood gets a canopy,
    // batched into one draw with no collider, prefab or per-plant Update.
    internal sealed class SurfaceGarden : IDisposable
    {
        private readonly Planet planet;
        private readonly Material ground;
        private readonly Mesh terrain;
        private readonly List<Vector3> bed;
        private readonly int[] starts;
        private readonly Vector2[] cover;
        private readonly List<int> restored=new();
        private readonly List<(float distance,int id)> near=new();
        private readonly List<Vector3> vertices=new();
        private readonly List<Color32> colors=new();
        private readonly List<int> indices=new();
        private Material plants;
        private GameObject root;
        private Mesh canopy;
        private Vector3 lastEye,firstTree;
        private float water=-1;
        private bool dirty,refresh;
        private static readonly int Datum=Shader.PropertyToID("_SeaLevel");

        internal SurfaceGarden(Planet planet,Mesh mesh,List<Vector3> bed,int[] starts,Material ground)
        {
            this.planet=planet;
            terrain=mesh;
            this.bed=bed;
            this.starts=starts;
            this.ground=ground;
            cover=new Vector2[bed.Count];
            // Harmonic interpolation matches the polygonal sea and AimWater.
            for (int i=0;i<bed.Count;i++) cover[i].y=1/bed[i].magnitude;
            terrain.SetUVs(2,cover);
        }

        internal void Restore(int tile)
        {
            if ((uint)tile>=(uint)(starts.Length-1) || cover[starts[tile]].x>0) return;
            restored.Add(tile);
            for(int i=starts[tile];i<starts[tile+1];i++) cover[i].x=1;
            dirty=true;
        }

        internal void Clear()
        {
            foreach(int tile in restored)
                for(int i=starts[tile];i<starts[tile+1];i++) cover[i].x=0;
            if (restored.Count>0) terrain.SetUVs(2,cover);
            restored.Clear();
            if (root!=null) root.SetActive(false);
            dirty=refresh=false;
        }

        internal void Flush()
        {
            if (!dirty) return;
            terrain.SetUVs(2,cover);
            dirty=false;
            refresh=true;
        }

        internal void Tick()
        {
            if (water!=planet.CurrentWaterRadius)
            {
                water=planet.CurrentWaterRadius;
                ground.SetFloat(Datum,water);
            }
            if (restored.Count==0) return;
            var view=Camera.main;
            if (view==null) return;
            var eye=planet.transform.InverseTransformPoint(view.transform.position);
            if (!refresh && (eye-lastEye).sqrMagnitude<16) return;
            refresh=false;
            lastEye=eye;
            near.Clear();
            foreach(int id in restored)
            {
                var sqr=(bed[starts[id]]-eye).sqrMagnitude;
                if (sqr<36*36) near.Add((sqr,id));
            }
            if (near.Count==0)
            {
                if (root!=null) root.SetActive(false);
                return;
            }
            if (root==null)
            {
                root=new GameObject("Restored canopy");
                root.transform.SetParent(planet.transform,false);
                canopy=new Mesh { name="Local biome foliage" };
                canopy.MarkDynamic();
                root.AddComponent<MeshFilter>().sharedMesh=canopy;
                plants=new Material(Resources.Load<Shader>("BiomeCanopy"));
                var renderer=root.AddComponent<MeshRenderer>();
                renderer.sharedMaterial=plants;
                renderer.shadowCastingMode=ShadowCastingMode.Off;
            }
            near.Sort();
            vertices.Clear();
            colors.Clear();
            indices.Clear();
            firstTree=default;
            if(planet.Ice?.Volume!=null) planet.Ice.Volume.TryGetTree(out firstTree);
            foreach(var (distance,id) in near)
            {
                int a=starts[id],end=starts[id+1];
                for(int b=a+1;b<end && vertices.Count<63000;b++)
                    Scatter(id,b-a,bed[a],bed[b],bed[b+1<end ? b+1 : a+1],distance);
                if(vertices.Count>=63000) break;
            }
            canopy.Clear();
            if (vertices.Count>0)
            {
                canopy.SetVertices(vertices);
                canopy.SetColors(colors);
                canopy.SetTriangles(indices,0);
            }
            root.SetActive(vertices.Count>0);
        }

        // Pick a stable barycentric sample on the actual floor triangle.
        // The dry test uses the final sea line to prevent submerged stems.
        private void Scatter(int tile,int face,Vector3 a,Vector3 b,Vector3 c,float distance)
        {
            var plane=Vector3.Cross(c-a,b-a).normalized;
            if(Mathf.Abs(Vector3.Dot(a.normalized,plane))<.69f) return;
            int clumps=distance<16*16 ? 5 : distance<25*25 ? 3 : 1;
            for (int k=0;k<clumps && vertices.Count<63000;k++)
            {
                uint seed=(uint)(1+tile*59+face*7+k);
                float u=Rand(ref seed),v=Rand(ref seed);
                if(u+v>1) { u=1-u; v=1-v; }
                u=.08f+.76f*u;
                v=.08f+.76f*v;
                float t=1-u-v;
                float datum=1/(t/a.magnitude+u/b.magnitude+v/c.magnitude);
                if (datum<=planet.HighWater+.025f) continue;
                Vector3 p=t*a+u*b+v*c;
                var up=p.normalized;
                if ((firstTree-p).sqrMagnitude<1.15f*1.15f || IsLanding(up)) continue;
                var east=Vector3.Cross(Mathf.Abs(up.y)>.98f ? Vector3.forward : Vector3.up,up).normalized;
                var right=Quaternion.AngleAxis(360*Rand(ref seed),up)*east;
                var fwd=Vector3.Cross(up,right);
                float size=.65f+.73f*Rand(ref seed);
                float chance=Rand(ref seed);
                // Low cover is denser than the larger landmarks. Their bases
                // dip just below the bed to stay planted on oblique slopes.
                var region=SurfaceBiome.At(p);
                bool tall=k==0 && chance>.39f &&
                    (region==Kind.Tropics || region==Kind.Woodland || region==Kind.Desert);
                var shadeAxis=Vector3.ProjectOnPlane(right,plane).normalized;
                float width=(tall ? .85f : region==Kind.Tropics ? .5f : .32f)*size;
                Shadow(p+up*.002f,shadeAxis*width,Vector3.Cross(plane,shadeAxis)*width);
                Plant(region,p-up*.016f,up,right,fwd,size,chance,k==0);
            }
        }

        private bool IsLanding(Vector3 up)
        {
            var sites=planet.Sites;
            float r=planet.Radius;
            for (int i=0;i<sites.Count;i++)
            {
                var pad=LandingSites.PadNormal(sites.Normal(i),sites.Forward(i),r);
                if ((up-pad).sqrMagnitude*r*r<3.35f*3.35f ||
                    (up-sites.Normal(i)).sqrMagnitude*r*r<2.6f*2.6f) return true;
            }
            return false;
        }

        private static float Rand(ref uint x)
        {
            x=unchecked(x*747796405u+2891336453u);
            uint v=unchecked(((x>>(int)((x>>28)+4))^x)*277803737u);
            return ((v^(v>>22))&0xffffff)/16777216f;
        }

        // Alpha 1 denotes a contact footprint. The other vertices use alpha
        // for wind, limited to 0.41. The patch lies in the bed triangle plane.
        private void Shadow(Vector3 p,Vector3 x,Vector3 z)
        {
            int i=vertices.Count;
            vertices.Add(p-x-z); colors.Add(new Color32(0,0,0,255));
            vertices.Add(p+x-z); colors.Add(new Color32(255,0,0,255));
            vertices.Add(p+x+z); colors.Add(new Color32(255,255,0,255));
            vertices.Add(p-x+z); colors.Add(new Color32(0,255,0,255));
            Tri(i,i+1,i+2);
            Tri(i,i+2,i+3);
        }

        private static readonly Color Moss=new(.14f,.36f,.028f);
        private static readonly Color Pine=new(.018f,.22f,.091f);
        private static readonly Color Jade=new(.031f,.52f,.205f);
        private static readonly Color Honey=new(1,.52f,.041f);
        private static readonly Color Coral=new(1,.087f,.051f);
        private static readonly Color Plum=new(.60f,.085f,.58f);
        private static readonly Color Sky=new(.26f,.65f,.78f);
        private static readonly Color Bark=new(.265f,.11f,.036f);

        private void Plant(Kind biome,Vector3 p,Vector3 up,Vector3 x,Vector3 z,float s,float random,bool large)
        {
            bool accent=large && random>.39f;
            switch (biome)
            {
                case Kind.Tropics:
                    if (accent)
                    {
                        var bend=p+(up*.73f+x*.16f)*s;
                        var crown=p+(up*1.48f+x*.23f)*s;
                        Stem(p,bend,.10f*s,.067f*s,Bark);
                        Stem(bend-up*.05f,crown,.071f*s,.055f*s,Bark*1.22f);
                        Rosette(crown,up,x,z,9,.29f*s,.99f*s,.138f*s,-.34f*s,Jade);
                        Rosette(crown,up,x,z,5,.30f*s,.41f*s,.105f*s,.14f*s,Moss);
                    }
                    Rosette(p,up,x,z,7,.24f*s,.38f*s,.09f*s,.09f*s,Jade);
                    if(random>.64f) Rosette(p,up,z,-x,6,.25f*s,.135f*s,.068f*s,.34f*s,Plum);
                    break;
                case Kind.Desert:
                    if(accent)
                    {
                        // Jointed cactus with two unequal arms and an orange bud.
                        var tip=p+up*(1.08f*s);
                        Stem(p,tip,.135f*s,.082f*s,Jade*.72f);
                        for(int side=-1;side<=1;side+=2)
                        {
                            var joint=p+up*((.42f+.11f*side)*s);
                            var elbow=joint+(x*(side*.29f)+up*.09f)*s;
                            Stem(joint,elbow,.089f*s,.072f*s,Jade*.62f);
                            Stem(elbow-up*.043f*s,elbow+up*.3f*s,.077f*s,.056f*s,Jade*.8f);
                        }
                        Rosette(tip-up*.03f,up,x,z,6,.095f*s,.155f*s,.064f*s,.16f*s,random>.73f ? Coral : Honey);
                    }
                    Rosette(p,up,x,z,8,.118f*s,.224f*s,.06f*s,.16f*s,random>.5f ? Jade : Moss);
                    break;
                case Kind.Woodland:
                    if (accent)
                    {
                        Stem(p,p+up*s*1.28f,.073f*s,.031f*s,Bark);
                        for(int layer=0;layer<3;layer++)
                        {
                            var start=p+up*s*(.24f+.33f*layer);
                            Stem(start,start+up*s*(.81f-.06f*layer),(.47f-.111f*layer)*s,
                                .014f*s,Pine*(.72f+.24f*layer));
                        }
                    }
                    Rosette(p,up,x,z,6,.18f*s,.24f*s,.046f*s,.103f*s,random>.7f ? Moss : Pine);
                    break;
                case Kind.Tundra:
                    Rosette(p,up,x,z,7,.13f*s,.19f*s,.061f*s,.058f*s,new Color(.18f,.39f,.26f));
                    if(large || random>.72f)
                    {
                        for(int i=0;i<3;i++)
                        {
                            Vector3 sprig=p+((x*(i-1)*.13f)+up*(.25f+.048f*i))*s;
                            Stem(p,sprig,.012f*s,.008f*s,Bark);
                            var berry=random>.69f ? Honey : Coral;
                            Stem(sprig-up*.068f*s,sprig,.028f*s,.064f*s,berry);
                            Stem(sprig,sprig+up*.061f*s,.064f*s,.022f*s,berry);
                        }
                    }
                    break;
                case Kind.PolarGarden:
                    Rosette(p,up,x,z,6,.19f*s,.26f*s,.057f*s,.24f*s,Jade);
                    if(large || random>.6f)
                    {
                        var bloom=p+(up*(large ? .74f : .48f)+x*.09f)*s;
                        Stem(p,bloom,.032f*s,.014f*s,Pine);
                        Rosette(bloom,up,x,z,7,.108f*s,.21f*s,.082f*s,.26f*s,Color.Lerp(Plum,Sky,random*.77f));
                        Rosette(bloom,up,z,-x,6,.125f*s,.091f*s,.047f*s,.29f*s,Sky);
                    }
                    break;
                default:
                    Rosette(p,up,x,z,7,.125f*s,.21f*s,.026f*s,.19f*s,Moss);
                    if(large || random>.6f)
                    {
                        var flower=p+(up*(.26f+.16f*random)+x*.04f)*s;
                        Stem(p,flower,.018f*s,.010f*s,Moss);
                        Rosette(flower,up,x,z,7,.048f*s,.137f*s,.057f*s,.101f*s,random>.77f ? Coral : Honey);
                        Stem(flower-up*.015f*s,flower+up*.063f*s,.042f*s,.026f*s,Honey);
                    }
                    break;
            }
        }

        private void Stem(Vector3 p,Vector3 tip,float bottom,float top,Color tint)
        {
            const int sides=7;
            var axis=(tip-p).normalized;
            var x=Vector3.Cross(axis,Mathf.Abs(axis.z)<.88f ? Vector3.forward : Vector3.up).normalized;
            var z=Vector3.Cross(axis,x);
            int start=vertices.Count;
            for (int i=0;i<sides;i++)
            {
                float angle=(Mathf.PI*2/sides)*i;
                var offset=x*Mathf.Cos(angle)+z*Mathf.Sin(angle);
                float tintShift=1+.14f*Mathf.Cos(angle*2);
                Add(p+offset*bottom,tint*(.49f*tintShift));
                Add(tip+offset*top,tint*(1.17f*tintShift));
            }
            for(int i=0;i<sides;i++)
            {
                int a=start+i*2,b=start+(i+1)%sides*2;
                Tri(a,b,a+1); Tri(a+1,b,b+1);
                if(i>0 && i<sides-1)
                {
                    Tri(start+1,a+1,b+1);
                    Tri(start,b,a);
                }
            }
        }

        // Each blade has a raised keel. Its two faces catch different light.
        private void Rosette(Vector3 p,Vector3 up,Vector3 x,Vector3 z,int count,float bend,
            float spread,float width,float lift,Color tint)
        {
            for(int j=0;j<count;j++)
            {
                float a=j*(2*Mathf.PI/count),sr=Mathf.Sin(a),cr=Mathf.Cos(a);
                float f=1-.08f*(j%3);
                var away=x*cr+z*sr;
                var side=(z*cr-x*sr)*width;
                var mid=p+(up*bend+away*(spread*.54f))*f;
                var tip=p+(up*lift+away*spread)*f;
                int i=vertices.Count;
                var leaf=tint*(.88f+.19f*cr);
                Add(p,leaf*.38f);
                Add(mid-side,leaf*.82f,.16f);
                Add(mid+up*(width*.55f),leaf*1.13f,.16f);
                Add(mid+side,leaf,.16f);
                Add(tip,Color.Lerp(leaf,Color.white,.18f),.41f);
                Tri(i,i+1,i+2); Tri(i,i+2,i+3);
                Tri(i+2,i+1,i+4); Tri(i+2,i+4,i+3);
            }
        }

        private void Add(Vector3 p,Color tint,float sway=0)
        {
            tint.a=sway;
            vertices.Add(p);
            colors.Add(tint);
        }

        private void Tri(int a,int b,int c)
        {
            indices.Add(a); indices.Add(b); indices.Add(c);
        }

        public void Dispose()
        {
            if (root!=null) Object.Destroy(root);
            if (canopy!=null) Object.Destroy(canopy);
            if (plants!=null) Object.Destroy(plants);
        }
    }
}
