using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;

namespace LittlePlanet.PlanetSystem
{
    // All deck geometry is static. Bake the pieces into one mesh per finish.
    internal sealed class StationView : StationModel
    {
        internal const float EyeHeight=1.53f;
        internal const float SuitScale=EyeHeight/PlanetIce.EyeHeight;
        internal readonly Camera Camera;
        internal readonly Transform Globe;
        private byte[] shownMap;
        private Texture2D meltTexture;

        internal void ApplyGlobeMap(byte[] map)
        {
            if (shownMap==map) return;
            shownMap=map;
            if (meltTexture!=null) Object.Destroy(meltTexture);
            var globe=Globe.GetComponent<MeshRenderer>().sharedMaterial;
            if (map==null) { globe.SetFloat("_ShowMelt",0); return; }
            meltTexture=OrbitalMelt.Texture(map,out float yaw);
            globe.SetTexture("_MeltMap",meltTexture);
            globe.SetFloat("_ShowMelt",1);
            Globe.rotation=Quaternion.Euler(0,yaw,0);
        }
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
        internal static Vector3 Hatch => pad+orientation*new Vector3(-1.48f,1.62f,-.09f);
        internal static bool AtHatch(Vector3 p)
        {
            // Boarding uses the same deck position locally and on the host.
            p.y=EyeHeight;
            return (Hatch-p).sqrMagnitude<2.35f*2.35f;
        }

        internal void ShowShuttle()
        {
            Camera.transform.position=pad+new Vector3(-.18f,2.65f,-7.35f);
            Camera.transform.LookAt(pad+new Vector3(0,1.04f,0));
            Camera.fieldOfView=Mathf.Max(44,2*Mathf.Atan(.55f/Camera.aspect)*Mathf.Rad2Deg);
        }

        internal StationView(Transform parent,bool menu) : base(parent)
        {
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
            PaintHull();
            Deck();
            // The observation window has no visible mesh.
            var window=root.gameObject.AddComponent<BoxCollider>();
            window.center=new Vector3(0,4,5.55f);
            window.size=new Vector3(16,8,.1f);
            Kiosk();
            Shuttle();
            BakeDeck();
        }

        public override void Dispose()
        {
            if (meltTexture!=null) Object.Destroy(meltTexture);
            base.Dispose();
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
            var ship=CreateShuttle();
            ship.localPosition=pad+Vector3.up*.07f;
            ship.localRotation=orientation;
            // Keep the shoulder camera outside the shell.
            ship.gameObject.AddComponent<MeshCollider>().sharedMesh=ship.GetComponent<MeshFilter>().sharedMesh;
        }

        // The deck extends farther behind spawn than towards the window.
        // Use the same bounds for local movement and incoming crew positions.
        internal static bool WithinDeck(Vector3 p) =>
            Mathf.Abs(p.x)<=7.1f && p.z>=-7.3f && p.z<=4.8f;

        internal bool CanWalk(Vector3 p)
        {
            if (!WithinDeck(p)) return false;
            Vector3 screen=Quaternion.Inverse(monitorAngle)*(p-monitor);
            if (Mathf.Abs(screen.x)<3.02f && Mathf.Abs(screen.z)<.73f) return false;
            Vector3 kiosk=Quaternion.Inverse(TerminalAngle)*(p-Terminal);
            if (Mathf.Abs(kiosk.x)<1.03f && Mathf.Abs(kiosk.z)<.56f) return false;
            Vector3 local=Quaternion.Inverse(orientation)*(p-pad);
            // Allow room for the splayed feet and the boarding steps on both sides.
            float x=Mathf.Abs(local.x);
            if (Mathf.Abs(local.z+.09f)<.62f && x<2.22f) return false;
            if (local.z>2.03f) return x>1.36f || local.z>2.72f;
            return x>1.84f || local.z< -2.63f;
        }
    }
}
