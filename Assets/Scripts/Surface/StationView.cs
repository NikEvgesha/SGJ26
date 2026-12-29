using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;

namespace LittlePlanet.PlanetSystem
{
    // Gameplay anchors match the metres and axes of the exported deck.
    internal sealed partial class StationView : StationModel
    {
        internal const float EyeHeight=1.53f;
        internal const float SuitScale=EyeHeight/PlanetIce.EyeHeight;
        internal readonly Camera Camera;
        internal readonly Transform Globe;
        private byte[] shownMap;
        private Texture2D meltTexture;
        private readonly DeckLighting lighting;
        internal void LightDeck(bool playing,Vector3 eye,StationCrew crew=null,bool onFoot=true) =>
            lighting?.Refresh(playing,eye,crew,onFoot);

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
            Globe.rotation=Quaternion.Euler(0,yaw-180,0);
        }
        // One through lane on the left. The launch bay and refit bench share the right side.
        private const float StairX=-2.65f, StairHalfWidth=2.4f;
        private static readonly Vector3 pad=new(4.25f,0,-.35f);
        private static readonly Quaternion orientation=Quaternion.Euler(0,180,0);
        private static readonly Vector3 monitor=new(-7.58f,2.044f,-9.403f);
        private static readonly Quaternion monitorAngle=Quaternion.Euler(0,180,0);
        internal const float TerminalScale=.9f;
        internal static readonly Vector3 Terminal=new(.83f,1.3f*TerminalScale,-3.08f);
        internal static readonly Quaternion TerminalAngle=Quaternion.Euler(0,145,0);

        // Two staggered rows leave the lift, the hatch and the stair clear for all eight crew.
        internal static Vector3 Spawn(int slot,bool returning)
        {
            int row=slot/4;
            float x=(returning ? -.18f : -1.57f)-(slot%4)*1.05f-row*.19f;
            return new Vector3(x,EyeHeight,(returning ? -.58f : -1.42f)+row*1.15f);
        }

        internal static float ArrivalYaw(int slot,bool returning,bool upgrade)
        {
            // Frame the board and the window beside the terminal for the lead player.
            if (upgrade && slot==0) return -169;
            Vector3 direction=(upgrade ? Terminal : Hatch)-Spawn(slot,returning);
            return Mathf.Atan2(direction.x,direction.z)*Mathf.Rad2Deg+(upgrade ? 0 : 3);
        }

        internal static bool AtTerminal(Vector3 eye)
        {
            var p=Quaternion.Inverse(TerminalAngle)*(eye-Terminal);
            return p.z<0 && Mathf.Abs(p.x)<=1.09f && p.x*p.x+p.z*p.z<=2f*2f;
        }
        internal static Vector3 Hatch => pad+orientation*new Vector3(1.48f,1.62f,-.09f);
        internal static bool AtHatch(Vector3 p)
        {
            // Boarding uses the same deck position locally and on the host.
            p.y=EyeHeight;
            return (Hatch-p).sqrMagnitude<2.10f*2.10f && !AtTerminal(p);
        }

        internal void ShowShuttle()
        {
            Camera.transform.position=pad+new Vector3(-1.19f,2.83f,-8.74f);
            Camera.transform.LookAt(pad+new Vector3(.02f,.36f,0));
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
            sky.SetFloat("_Surface",menu ? 2 : 3);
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
            Globe.position=new Vector3(-7.30f,5.61f,-40);
            Globe.localScale=Vector3.one*7.07f;
            var ship=Habitat("Habitat",true);
            var floor=ship.Find("Sole").GetComponent<MeshRenderer>();
            var side=orientation*Vector3.right;
            floor.sharedMaterial.SetVector("_Launch",new Vector4(pad.x,pad.z,side.x,side.z));
            floor.sharedMaterial.SetFloat("_StairX",StairX);
            lighting=new DeckLighting(Camera,floor);
            BindDock(ship,floor,Shuttle());
        }

        public override void Dispose()
        {
            if (meltTexture!=null) Object.Destroy(meltTexture);
            lighting?.Dispose();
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

        internal RectTransform ProgressScreen() =>
            ScreenPanel("Planet progress",monitor,monitorAngle,new(840,504),.006f);

        internal RectTransform TerminalScreen() =>
            ScreenPanel("Research terminal",Terminal,TerminalAngle,new(560,340),.003f*TerminalScale);

        internal RectTransform ScreenPanel(string title,Vector3 position,Quaternion angle,Vector2 size,float scale)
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

        private Transform Shuttle()
        {
            var ship=CreateShuttle();
            ship.localPosition=pad+Vector3.up*.027f;
            ship.localRotation=orientation;
            // Keep the shoulder camera outside the shell.
            var shell=ship.GetComponentInChildren<MeshFilter>();
            shell.gameObject.AddComponent<MeshCollider>().sharedMesh=shell.sharedMesh;
            return ship;
        }

        internal static bool WithinDeck(Vector3 p) =>
            Mathf.Abs(p.x)<=19.4f && p.z>=-9.38f && p.z<=13.35f;

        internal static float Ground(Vector3 p)
        {
            if (p.z>=4) return 1.08f;
            if (Mathf.Abs(p.x-StairX)<StairHalfWidth)
                return Mathf.Clamp((p.z-1.39f)*.45f,0,1.08f);
            return 0;
        }

        internal bool DoorOpen;
        internal bool CanWalk(Vector3 p,float rise=0) => FloorClear(p,museum.Clear,garden.Clear,DoorOpen,rise);

        internal static bool FloorClear(Vector3 p,bool museumClear,bool gardenClear,bool washroomClear,float rise=0)
        {
            if (!WithinDeck(p)) return false;
            float a=Mathf.Abs(p.x), z=p.z;
            bool Inside(float x,float depth,float halfX,float halfZ) =>
                Mathf.Abs(p.x-x)<halfX && Mathf.Abs(z-depth)<halfZ;
            if (z<4.52f)
            {
                // The rails close the entire edge except at the new stair landing.
                float across=Mathf.Abs(p.x-StairX);
                if (z>3.61f && across>StairHalfWidth-.29f) return false;
                if (z>1.3f && Mathf.Abs(across-StairHalfWidth)<.28f) return false;
                if (Inside(-5.85f,3.18f,.61f,.61f) || Inside(.53f,3.18f,.61f,.61f)) return false;

                // Only the collection has a partition and arched entrance.
                if (z< -2 && Mathf.Abs(p.x+10.6f)<.49f) return false;
                if (z> -2.99f && Mathf.Abs(p.x+6.85f)<.51f) return false;
                if (Inside(-5.81f,-1.69f,.68f,.68f)) return false;
                if (Mathf.Abs(z+2.47f)<.58f && p.x< -6.4f && p.x> -11 &&
                    (!museumClear || Mathf.Abs(p.x+8.74f)>1.01f)) return false;
                if (Inside(14,-3.62f,1.93f,1.31f) || Inside(-14,-2.7f,3.68f,1.53f) ||
                    Inside(-16,-6.68f,3.21f,1.08f) || Inside(10.15f,2.38f,1.49f,1.39f) ||
                    (z>1.86f && p.x>7 && p.x<9) || (z>2.61f && a>7)) return false;
                if (Inside(12.12f,2.85f,.81f,.86f) || Inside(18.83f,2.11f,.83f,.812f) || Inside(-18.9f,2,.83f,.812f)) return false;
            }
            if (p.x>5.815f && Mathf.Abs(z-StationClub.GardenZ)<.52f &&
                (!gardenClear || Mathf.Abs(p.x-12.85f)>1.27f)) return false;
            // Rounded door posts project past the observation windows.
            if (z>StationClub.GardenZ-.82f && z<StationClub.GardenZ &&
                Mathf.Abs(Mathf.Abs(p.x-12.85f)-1.92f)<.53f) return false;
            if ((new Vector2(p.x-18.812f,z-5.658f)).sqrMagnitude<.765f*.765f) return false;
            if (z>=6)
            {
                if (Mathf.Abs(a-5.75f)<.51f || Inside(-5.08f,6.94f,.64f,.64f) || Inside(5.08f,6.94f,.64f,.64f) || (a>4.21f && a<5.78f && Mathf.Abs(z-11.48f)<.69f)) return false;
                if (Inside(0,9.35f,1.35f,2.1f) || StationSeats.TableBlocks(p) ||
                    StationSeats.Height(p)>rise) return false;
                // Keep the round lamp table separate from the sofa so the aisle behind the goal stays open.
                var lamp=new Vector2(p.x-1.31f,z-12.54f);
                if (lamp.sqrMagnitude<.68f*.68f) return false;
                if (p.x< -8 && p.x> -17.48f && z>12.03f) return false;
                if (z>11.24f && p.x> -8.22f && p.x< -5.8f && (Mathf.Abs(p.x+6.87f)>.45f || z>12.55f || !washroomClear && Mathf.Abs(z-11.85f)<.25f)) return false;
                if (Inside(-18.17f,12.91f,.76f,.76f)) return false;
                for (int i=0;i<4;i++) if (Inside(8.3f+3*i,11.235f,1.04f,2.535f)) return false;
            }
            if (p.x<.35f && p.x> -4.52f && z< -9.09f) return false;
            Vector3 screen=Quaternion.Inverse(monitorAngle)*(p-monitor);
            if (Mathf.Abs(screen.x)<3.02f && Mathf.Abs(screen.z)<.73f) return false;
            Vector3 kiosk=Quaternion.Inverse(TerminalAngle)*(p-Terminal);
            if (Mathf.Abs(kiosk.x)<1.19f && Mathf.Abs(kiosk.z-.081f)<.67f) return false;
            Vector3 local=Quaternion.Inverse(orientation)*(p-pad);
            // Allow room for the splayed feet and the boarding steps on both sides.
            float x=Mathf.Abs(local.x);
            if (Mathf.Abs(local.z+.09f)<.62f && x<2.22f) return false;
            if (local.z>2.03f) return x>1.36f || local.z>2.72f;
            return x>1.89f || local.z< -2.84f;
        }
    }
}
