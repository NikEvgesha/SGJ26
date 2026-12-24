using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace LittlePlanet.PlanetSystem
{
    // All deck geometry is static. Bake the pieces into one mesh per finish.
    internal sealed class StationView : IDisposable
    {
        internal const float EyeHeight=1.53f;
        internal const float SuitScale=EyeHeight/PlanetIce.EyeHeight;
        internal readonly Camera Camera;
        internal readonly Transform Globe;
        private bool hasMeltMap;

        internal void ApplyGlobeMap(byte[] map)
        {
            if (hasMeltMap || map==null) return;
            var texture=Own(OrbitalMelt.Texture(map,out float yaw));
            var globe=Globe.GetComponent<MeshRenderer>().sharedMaterial;
            globe.SetTexture("_MeltMap",texture);
            globe.SetFloat("_ShowMelt",1);
            Globe.rotation=Quaternion.Euler(0,yaw,0);
            hasMeltMap=true;
        }
        private readonly Transform root;
        private readonly List<Object> owned=new();
        private readonly Dictionary<Material,List<CombineInstance>> batches=new();
        private readonly Dictionary<PrimitiveType,Mesh> shapes=new();
        private static readonly Vector3 pad=new(2.7f,0,2.15f);
        private static readonly Quaternion orientation=Quaternion.Euler(0,-123,0);
        private static readonly Vector3 monitor=new(-4.35f,2.52f,3.04f);
        private static readonly Quaternion monitorAngle=Quaternion.Euler(0,-26,0);
        internal const float TerminalScale=.8f;
        internal static readonly Vector3 Terminal=new(-.15f,1.3f*TerminalScale,-.35f);
        internal static readonly Quaternion TerminalAngle=Quaternion.identity;
        internal static bool AtTerminal(Vector3 eye)
        {
            var p=Quaternion.Inverse(TerminalAngle)*(eye-Terminal);
            return p.z<0 && Mathf.Abs(p.x)<=1.32f && p.x*p.x+p.z*p.z<=2.1f*2.1f;
        }
        private Material steel, slate, white, amber, glass, cyan, strip, gold;
        private Matrix4x4 basis=Matrix4x4.identity;
        internal static Vector3 Hatch => pad+orientation*new Vector3(-1.19f,1.4f,.55f);
        internal static bool AtHatch(Vector3 p)
        {
            // Boarding uses the same deck position locally and on the host.
            p.y=EyeHeight;
            return (Hatch-p).sqrMagnitude<2.35f*2.35f;
        }

        internal void ShowShuttle()
        {
            Camera.transform.position=pad+new Vector3(-.25f,3.13f,-5.45f);
            Camera.transform.LookAt(pad+new Vector3(.03f,1.03f,0));
            Camera.fieldOfView=Mathf.Max(50,2*Mathf.Atan(.67f/Camera.aspect)*Mathf.Rad2Deg);
        }

        internal StationView(Transform parent,bool menu)
        {
            root=parent;
            var eye=new GameObject("Observation camera") {tag="MainCamera"};
            eye.transform.SetParent(root,false);
            Camera=eye.AddComponent<Camera>();
            eye.AddComponent<AudioListener>();
            Camera.nearClipPlane=.035f;
            Camera.orthographic=menu;
            Camera.fieldOfView=Expedition.Fov;
            Camera.clearFlags=CameraClearFlags.Skybox;
            var sky=Own(new Material(Resources.Load<Shader>("EclipseSky")));
            sky.SetFloat("_Surface",menu ? 2 : 1);
            eye.AddComponent<Skybox>().material=sky;
            var sun=new GameObject("Orbital sun").AddComponent<Light>();
            sun.transform.SetParent(root,false);
            sun.type=LightType.Directional;
            sun.transform.rotation=Quaternion.LookRotation(new Vector3(.65f,-.79f,.24f));
            Globe=BuildGlobe(menu);
            if (menu)
            {
                Globe.gameObject.AddComponent<SphereCollider>().radius=1;
                return;
            }
            Globe.position=new Vector3(4,20,60);
            Globe.localScale=Vector3.one*17.6f;
            steel=Finish(0x293d54); slate=Finish(0x101f31); white=Finish(0xdce9ef);
            amber=Finish(0xe97827); glass=Finish(0x0b243e); cyan=Finish(0x69daff,1.45f);
            strip=Finish(0xd5f7ff,1.8f); gold=Finish(0xffb45c,1.3f);
            Deck();
            // The observation window has no visible mesh.
            var window=root.gameObject.AddComponent<BoxCollider>();
            window.center=new Vector3(0,4,5.55f);
            window.size=new Vector3(16,8,.1f);
            Kiosk();
            Shuttle();
            foreach (var pair in batches)
            {
                Mesh mesh=Own(new Mesh {name=pair.Key.name,indexFormat=IndexFormat.UInt32});
                mesh.CombineMeshes(pair.Value.ToArray());
                Render(mesh,pair.Key).gameObject.AddComponent<MeshCollider>().sharedMesh=mesh;
            }
            batches.Clear();
        }

        private T Own<T>(T obj) where T:Object { owned.Add(obj); return obj; }
        public void Dispose() { foreach(var obj in owned) Object.Destroy(obj); }

        private Transform Render(Mesh mesh,Material mat)
        {
            var obj=new GameObject(mesh.name);
            obj.transform.SetParent(root,false);
            obj.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=obj.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=mat;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            return obj.transform;
        }

        private Transform BuildGlobe(bool menu)
        {
            var grid=PlanetLayout.Grid();
            // The main menu uses a round silhouette to mask its buttons.
            var relief=menu ? null : PlanetLayout.Active.BuildHeights(grid);
            Vector3 Point(Vector3 dir) => relief==null ? dir : dir*(1+relief[dir]/PlanetLayout.Radius);
            var vertices=new List<Vector3>();
            var uv=new List<Vector2>();
            var indices=new List<int>();
            foreach (var tile in grid)
            {
                int first=vertices.Count;
                float shade=Mathf.Repeat(tile.Index*.618034f,1);
                vertices.Add(Point(tile.Center.normalized));
                uv.Add(new Vector2(1,shade));
                for (int j=0;j<tile.Corners.Length;j++)
                {
                    vertices.Add(Point(tile.Corners[j].normalized));
                    uv.Add(new Vector2(0,shade));
                    indices.Add(first);
                    indices.Add(first+1+j);
                    indices.Add(first+1+(j+1)%tile.Corners.Length);
                }
            }
            var globe=Own(new Mesh {name="Ice planet"});
            globe.SetVertices(vertices);
            globe.SetUVs(0,uv);
            globe.SetTriangles(indices,0);
            return Render(globe,Own(new Material(Resources.Load<Shader>("OrbitalGlobe"))));
        }

        private Material Finish(int rgb,float glow=0)
        {
            var m=Own(new Material(Resources.Load<Shader>("SurfaceKit")) {name="Deck "+rgb.ToString("X6")});
            m.color=new Color32((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,255);
            m.SetFloat("_Glow",glow);
            batches[m]=new List<CombineInstance>();
            return m;
        }

        private void Part(Material mat,Vector3 position,Vector3 size,Vector3 rotation=default,
            PrimitiveType kind=PrimitiveType.Cube)
        {
            if (!shapes.TryGetValue(kind,out var mesh))
            {
                var temp=GameObject.CreatePrimitive(kind);
                shapes[kind]=mesh=temp.GetComponent<MeshFilter>().sharedMesh;
                temp.SetActive(false);
                Object.Destroy(temp);
            }
            batches[mat].Add(new CombineInstance {mesh=mesh,
                transform=basis*Matrix4x4.TRS(position,Quaternion.Euler(rotation),size)});
        }

        private void Deck()
        {
            // One extra row behind the spawn point leaves room for the shoulder camera.
            Part(slate,new(0,-.17f,-1),new(18,.3f,15));
            for (int x=-4;x<4;x++)
            for (int z=-4;z<3;z++)
                Part(steel,new(1+2*x,-.05f,1+2*z),new(1.982f,.1f,1.982f));
            Part(slate,new(0,8.5f,-1),new(18,.4f,15));
            Part(steel,new(0,4,-8.2f),new(17,9,.5f));
            Part(slate,new(0,1.65f,-7.91f),new(3.5f,3.3f,.21f));
            Part(cyan,new(0,3.12f,-7.77f),new(2,.035f,.04f));
            for (int j=-4;j<=3;j++)
            {
                Part(steel,new(0,8.18f,j*1.9f),new(17,.31f,.32f));
                Part(strip,new(0,8,j*1.9f),new(10,.02f,.07f));
            }
            foreach (int side in new[]{-1,1})
            {
                Part(steel,new(side*8.15f,3.9f,-1),new(.4f,8.3f,15));
                for (int z=-7;z<=5;z+=2)
                {
                    Part(slate,new(side*7.9f,3.5f,z),new(.36f,7,.2f));
                    Part(white,new(side*7.74f,3.65f,z),new(.24f,6,.1f));
                    Part(cyan,new(side*7.58f,2,z),new(.04f,1.45f,.05f));
                }
                // Angled viewport ribs and handrails.
                Part(slate,new(side*7,4,5.64f),new(1.2f,9,1),new(0,0,side*12));
                Part(white,new(side*6.92f,4,5.05f),new(.41f,9,.27f),new(0,0,side*12));
                Part(strip,new(side*6.65f,4,4.95f),new(.044f,9,.06f),new(0,0,side*12));
                Part(steel,new(side*5.45f,7.44f,5.54f),new(4.6f,1,.8f),new(0,0,-side*33));
                Part(steel,new(side*1.55f,1.38f,-7.76f),new(.15f,3,.1f));
                Part(white,new(side*.72f,1.45f,-7.79f),new(1.39f,2.88f,.1f));
                Part(amber,new(side*.72f,1.1f,-7.70f),new(1.39f,.17f,.08f));
                Part(slate,new(side*6.5f,.006f,-1),new(.2f,.012f,13.8f));
                Part(cyan,new(side*6.5f,.014f,-1),new(.037f,.014f,13.6f));
            }
            Part(steel,new(0,.29f,5.55f),new(16,.58f,.78f));
            Part(white,new(0,.59f,5.53f),new(16,.08f,.81f));
            Part(cyan,new(0,.39f,5.14f),new(16,.03f,.05f));
            Part(slate,new(0,1,5.35f),new(16,.072f,.12f));
            for (int i=-4;i<=4;i++) Part(steel,new(i*1.8f,.8f,5.35f),new(.064f,.41f,.09f));
            basis=Matrix4x4.TRS(monitor,monitorAngle,Vector3.one);
            Part(slate,new(0,0,.12f),new(5.36f,3.32f,.26f));
            Part(glass,Vector3.zero,new(5.08f,3.05f,.04f));
            Part(steel,new(0,-2.08f,.1f),new(4.66f,.88f,.54f));
            Part(slate,new(0,-2.42f,0),new(5.08f,.2f,.85f));
            Part(cyan,new(0,-2.29f,-.18f),new(4.12f,.025f,.02f));
            foreach (int side in new[]{-1,1})
            {
                Part(white,new(side*2.67f,0,.09f),new(.12f,3.18f,.27f));
                Part(cyan,new(side*2.59f,0,-.02f),new(.026f,2.87f,.035f));
                Part(white,new(side*2.12f,-2.02f,-.2f),new(.26f,.74f,.12f));
            }
        }

        private void Kiosk()
        {
            basis=Matrix4x4.TRS(Terminal,TerminalAngle,Vector3.one*TerminalScale);
            Part(slate,new(0,-1.23f,.04f),new(1.48f,.14f,.76f));
            Part(steel,new(0,-.87f,.1f),new(1.12f,.62f,.42f));
            Part(amber,new(0,-.91f,-.12f),new(1.14f,.12f,.04f));
            Part(slate,new(0,0,.087f),new(1.84f,1.17f,.19f));
            Part(glass,Vector3.zero,new(1.69f,1.025f,.04f));
            Part(gold,new(0,-.55f,-.022f),new(.6f,.016f,.01f));
            for (int i=-1;i<=1;i+=2)
            {
                Part(white,new(.92f*i,0,.065f),new(.095f,1.1f,.19f));
                Part(amber,new(.92f*i,.38f,-.038f),new(.096f,.12f,.02f));
                Part(gold,new(.87f*i,0,-.024f),new(.012f,.75f,.01f));
            }
        }

        internal RectTransform ProgressScreen() =>
            ScreenPanel("Planet progress",monitor,monitorAngle,new(840,504),.006f);

        internal RectTransform TerminalScreen() =>
            ScreenPanel("Research terminal",Terminal,TerminalAngle,new(560,340),.003f*TerminalScale);

        private RectTransform ScreenPanel(string title,Vector3 position,Quaternion angle,Vector2 size,float scale)
        {
            var screen=new GameObject(title,typeof(RectTransform),typeof(Canvas));
            var rect=(RectTransform)screen.transform;
            rect.SetParent(root,false);
            var canvas=screen.GetComponent<Canvas>();
            canvas.renderMode=RenderMode.WorldSpace;
            canvas.worldCamera=Camera;
            rect.sizeDelta=size;
            rect.localScale=Vector3.one*scale;
            rect.localRotation=angle;
            rect.localPosition=position+angle*new Vector3(0,0,-.035f);
            return rect;
        }

        private void Shuttle()
        {
            basis=Matrix4x4.TRS(pad,orientation,Vector3.one);
            Part(slate,new(0,.02f,0),new(6,.024f,6),default,PrimitiveType.Cylinder);
            Part(steel,new(0,.05f,0),new(5.5f,.018f,5.5f),default,PrimitiveType.Cylinder);
            Part(slate,new(0,.069f,0),new(3.1f,.005f,4.87f),default,PrimitiveType.Cylinder);
            for (int i=0;i<36;i++)
            {
                float a=i*10*Mathf.Deg2Rad;
                Part(i%3==0 ? gold : amber,new(2.87f*Mathf.Sin(a),.051f,2.87f*Mathf.Cos(a)),
                    new(.4f,.02f,.077f),new(0,i*10,0));
            }
            // Pressurised cabin, sloping windscreen and an armoured nose.
            Part(slate,new(0,.76f,0),new(1.94f,.38f,3.8f));
            Part(white,new(0,1.48f,-.36f),new(2.12f,1.47f,3.16f));
            Part(white,new(0,1.09f,1.8f),new(1.94f,.8f,1.54f),new(12,0,0));
            Part(glass,new(0,1.76f,1.51f),new(1.91f,.65f,1.32f),new(33,0,0));
            Part(steel,new(0,1.78f,1.55f),new(.072f,.68f,1.31f),new(33,0,0));
            Part(amber,new(0,1.49f,-1.23f),new(2.16f,1.52f,.46f));
            Part(white,new(0,2.24f,-.18f),new(1.67f,.18f,2.57f));
            Part(steel,new(0,2.4f,-.58f),new(.92f,.17f,1.27f));
            Part(amber,new(0,.91f,2.56f),new(1.93f,.27f,.15f),new(12,0,0));
            foreach(int s in new[]{-1,1})
            {
                Part(white,new(s*1.48f,.94f,-.98f),new(1.6f,.2f,1.5f),new(0,s*21,s*6));
                Part(amber,new(s*1.92f,1.5f,-1.74f),new(.14f,1.56f,1.03f),new(-24,0,-s*12));
                Part(slate,new(s*.68f,1.16f,2.60f),new(.47f,.15f,.14f),new(12,0,0));
                Part(strip,new(s*.68f,1.16f,2.68f),new(.38f,.085f,.025f),new(12,0,0));
                Part(glass,new(s*1.06f,1.86f,.76f),new(.064f,.46f,.66f));
                Part(slate,new(s*1.076f,1.28f,-.33f),new(.077f,1.36f,1.07f));
                Part(steel,new(s*1.126f,1.29f,-.33f),new(.04f,1.21f,.91f));
                Part(cyan,new(s*1.157f,1.59f,-.33f),new(.034f,.17f,.54f));
                Part(gold,new(s*1.157f,1.26f,.01f),new(.036f,.16f,.05f));
                foreach(float z in new[]{-1.42f,1.43f})
                {
                    Part(slate,new(s*.86f,.16f,z),new(.48f,.18f,.61f));
                    Part(white,new(s*.76f,.47f,z),new(.18f,.59f,.24f),new(0,0,s*21));
                }
                void Engine(float z,float width,float length,Material m) =>
                    Part(m,new(s*1.55f,1.13f,z),new(width,length/2,width),new(90,0,0),PrimitiveType.Cylinder);
                Engine(-1.28f,.85f,1.95f,white);
                Engine(-.46f,.9f,.24f,amber);
                Engine(-.31f,.67f,.1f,slate);
                Engine(-.24f,.43f,.06f,cyan);
                Engine(-2.28f,.95f,.52f,steel);
                Engine(-2.56f,.71f,.09f,cyan);
            }
        }

        internal bool CanWalk(Vector3 p)
        {
            if (Mathf.Abs(p.x)>7.1f || p.z< -7.3f || p.z>4.8f) return false;
            Vector3 screen=Quaternion.Inverse(monitorAngle)*(p-monitor);
            if (Mathf.Abs(screen.x)<3.02f && Mathf.Abs(screen.z)<.73f) return false;
            Vector3 kiosk=Quaternion.Inverse(TerminalAngle)*(p-Terminal);
            if (Mathf.Abs(kiosk.x)<1.03f && Mathf.Abs(kiosk.z)<.56f) return false;
            Vector3 local=Quaternion.Inverse(orientation)*(p-pad);
            float width=local.z<0 ? 2.61f : 1.36f;
            return Mathf.Abs(local.x)>width || local.z< -2.94f || local.z>2.98f;
        }
    }
}
