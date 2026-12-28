#if UNITY_EDITOR
// Run in a disposable batch project, see task 026. Never enters a player's world.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using LittlePlanet.PlanetSystem;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object=UnityEngine.Object;
using Stage=LittlePlanet.PlanetSystem.Stage;

public static class PlanetSizeReview
{
    const string Key="PlanetSizeReview.active";
    const BindingFlags Private=BindingFlags.NonPublic|BindingFlags.Instance;
    static int frame,index,delay;
    static PlanetLayout original,copy;
    static string baseline;
    static readonly HashSet<string> ids=new();
    static readonly FieldInfo Active=typeof(PlanetLayout).GetField("active",BindingFlags.Static|BindingFlags.NonPublic);
    static readonly MethodInfo Land=typeof(SurfaceSession).GetMethod("Land",Private);
    static readonly FieldInfo Heading=typeof(SurfaceSession).GetField("heading",Private);
    static readonly FieldInfo Pose=typeof(SurfaceSession).GetField("pose",Private);
    static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
    const int Hz=30;
    const float Dt=1f/Hz;
    static void Check(bool value,string message) { if (!value) throw new Exception(message); }

    static void Workshop()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/PlanetEditor.unity");
        var w=Object.FindFirstObjectByType<PlanetWorkshop>();
        var source=PlanetLayout.Active;
        string revision=source.Revision;
        void Call(string name,params object[] args) => typeof(PlanetWorkshop).GetMethod(name,Private).Invoke(w,args);
        T Field<T>(string name)=>(T)typeof(PlanetWorkshop).GetField(name,Private).GetValue(w);
        Call("Initialize");
        int wet=Field<int>("wetCount");
        PlanetLayout prior=null;
        foreach (int metres in PlanetLayout.TrialRadii)
        {
            Call("SetComparisonRadius",metres);
            var map=Field<PlanetLayout>("map");
            Check(!prior && map && map!=source && map.MapRadius==metres && map.IsTrial,"editor transition");
            string before=map.Revision;
            Call("SetIceVisible",true);
            Call("Stamp",0);
            Call("ChangeWaterRadius",1f);
            Call("SetIceVisible",false);
            Check(Field<int>("wetCount")==wet && before==map.Revision && Field<MeshCollider>("picker").sharedMesh,"read only");
            Check(PlanetLayout.Active==source && source.Revision==revision,"source protection");
            prior=map;
        }
        Call("SetComparisonRadius",0);
        Check(!prior && Field<PlanetLayout>("map")==source && !EditorUtility.IsDirty(source),"editor restore");
        Debug.Log($"QA Editor preview PASS {wet} wet centres");
    }

    static void Orbit(Planet p,byte[] pixels,int r)
    {
        p.gameObject.SetActive(false);
        var go=new GameObject("Orbit review");
        using var view=new StationView(go.transform,false);
        view.ApplyGlobeMap(pixels);
        var cam=view.Camera;
        cam.transform.position=new Vector3(-1.5f,2.3f,-6.05f);
        cam.transform.LookAt(view.Globe.position);
        cam.fieldOfView=41;
        view.LightDeck(false,Vector3.zero,null,false);
        var rt=RenderTexture.GetTemporary(1200,720,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Default,4);
        var prev=RenderTexture.active;
        cam.targetTexture=rt;cam.aspect=1200f/720;
        cam.Render();
        var srgb=RenderTexture.GetTemporary(1200,720,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
        Graphics.Blit(rt,srgb);RenderTexture.active=srgb;
        var t=new Texture2D(1200,720,TextureFormat.RGB24,false);
        t.ReadPixels(new Rect(0,0,1200,720),0,0);t.Apply();
        File.WriteAllBytes($"Travel/orbit{r}.jpg",t.EncodeToJPG(96));
        cam.targetTexture=null;RenderTexture.active=prev;
        RenderTexture.ReleaseTemporary(srgb);RenderTexture.ReleaseTemporary(rt);
        Object.Destroy(t);Object.Destroy(go);
    }

    public static void Run()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Batch mode only");
        Workshop();
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        EditorSceneManager.playModeStartScene=null;
        SessionState.SetBool(Key,true);
        EditorApplication.EnterPlaymode();
    }
    [InitializeOnLoadMethod] static void Watch() => EditorApplication.update+=Frame;
    static void Finish(int status)
    {
        if (original) Active.SetValue(null,original);
        SessionState.SetBool(Key,false);
        EditorApplication.Exit(status);
    }
    static void Load()
    {
        int radius=PlanetLayout.TrialRadii[index];
        copy=original.CopyAtRadius(radius);
        Active.SetValue(null,copy);
        typeof(ExpeditionLink).GetField("sites",Private).SetValue(Expedition.Current.Link,null);
        var guest=original.CopyAtRadius(radius);
        Check(ids.Add(copy.Revision) && copy.Revision==guest.Revision,"trial identity");
        Object.Destroy(guest);
        Check(!EditorUtility.IsPersistent(copy) && copy.Landing==original.Landing,"copy");
        Check(Mathf.Abs((copy.WaterRadius-radius)-(original.WaterRadius-original.MapRadius))<.0001f,"sea offset");
        Check(Enumerable.Range(0,PlanetLayout.Grid().Count).All(i=>original.Wet(i)==copy.Wet(i)),"shoreline");
        Debug.Log($"QA begin R={radius} revision={copy.Revision}");
        UnityEngine.SceneManagement.SceneManager.LoadScene("SampleScene");
        delay=8;
    }

    static void Frame()
    {
        if(!SessionState.GetBool(Key,false)||!EditorApplication.isPlaying||!Application.isPlaying)return;
        try
        {
            if (++frame<7) return;
            if (frame==7)
            {
                CultureInfo.CurrentCulture=Inv;
                WorldSave.Folder=Path.GetFullPath("TravelWorlds");
                original=PlanetLayout.Active;
                Check(!original.IsTrial,"start without command-line presets");
                ids.Add(baseline=original.Revision);
                ClubTests.Run();
                StationScene.CheckRoutes();
                FirstTreeTests.Run();
                PlanetIce.CheckWaterScanBelt();
                var ex=Expedition.Open(); ex.enabled=false;
                var link=ex.Link;
                link.Go(Stage.Hub); link.Arrive();
                Check(link.SetAboard(true,new(1.385f,1.53f,-1.09f)),"board");
                link.Go(Stage.Planet);
                Directory.CreateDirectory("Travel");
                Load();return;
            }
            if (--delay>0) return;
            var s=Object.FindFirstObjectByType<SurfaceSession>();
            s.enabled=false;
            Physics.SyncTransforms();
            Measure(s,s.GetComponent<Planet>());
            Check(!EditorUtility.IsDirty(original) && original.Revision==baseline,"changed source");
            if (++index==PlanetLayout.TrialRadii.Length)
            {
                Debug.Log("QA PASS planet sizes");
                Finish(0);
            }
            else Load();
        }
        catch (Exception e) {Debug.LogError("QA FAIL "+e); Finish(1);}
    }

    static void Measure(SurfaceSession s,Planet p)
    {
        int r=(int)p.Radius;
        Check(r==copy.MapRadius && p.Ice.Volume.Removed==0,"radius or ice state");
        var ice=p.Ice;var vol=ice.Volume;
        var start=p.Landing;
        var east=Vector3.Cross(Vector3.up,start).normalized;
        var lab=new CrewResearch();
        lab.Settle(1000,0,1000);
        Check(lab.Buy(Research.Lance,0) && lab.Buy(Research.Water,0),"base tools");
        var grid=PlanetLayout.Grid();
        if(index==0)
        {
            using var cells=new StreamWriter("Travel/grid.csv");
            cells.WriteLine("id,x,y,z,h,wet");
            foreach(var t in grid)
            {
                var n=t.Center.normalized;
                cells.WriteLine($"{t.Index},{n.x:R},{n.y:R},{n.z:R},{copy.Height(t.Index):F4},{(copy.Wet(t.Index)?1:0)}");
            }
        }
        var wet=grid.Where(t=>copy.Wet(t.Index)&&ice.InBelt(t.Center)).OrderByDescending(t=>Vector3.Dot(t.Center.normalized,start)).First();
        var coast=wet.Center.normalized;
        float yaw=Vector3.SignedAngle(east,Vector3.ProjectOnPlane(coast,start),start);
        double global=(double)typeof(IceVolume).GetField("totalVolume",Private).GetValue(vol);
        double threshold=global*IceOcean.UnlockFraction;
        vol.Removed=threshold+.001;
        p.SetEquatorMelt(vol.MeltFraction);
        var home=start*ice.Ground(start);
        Check(p.CurrentWaterRadius>0 && p.CurrentWaterRadius<copy.WaterRadius+.02f,"water activation");
        bool scan=ice.FindWater(home,12,out _);
        Check(ice.FindWater(home,220,out var target),"water target");
        Check(!scan && ice.InBelt(target),"scanner outside melt belt");
        float straight=Vector3.Distance(home,target);
        float lat=Mathf.Asin(target.normalized.y)*Mathf.Rad2Deg;
        var directions=grid.Select(g=>g.Center.normalized).ToArray();
        int Nearest(Vector3 n)
        {
            float best=-2; int id=-1;
            for(int i=0;i<directions.Length;i++)
            {
                float dot=Vector3.Dot(n,directions[i]);if(dot>best){id=i;best=dot;}
            }
            return id;
        }
        Debug.Log($"QA R{r} shore {wet.Index}, yaw {yaw:F2}, scanner12 {scan}, nearest {straight:F2} m at {lat:F3}, sea {threshold:F1} m3");
        vol.Removed=0;p.SetEquatorMelt(0);
        var picker=p.GetComponent<MeshCollider>();
        var tri=new List<int>();
        foreach (var t in grid) for(int i=0;i<t.Corners.Length;i++) tri.Add(t.Index);
        int TileAt(Vector3 n)
        {
            if (!picker.Raycast(new Ray(p.transform.TransformPoint(n*r*3),-p.transform.TransformDirection(n)),out var h,3*r))
                throw new Exception("No terrain");
            return tri[h.triangleIndex];
        }
        Check(TileAt(start)==copy.Landing && Nearest(coast)==wet.Index,"tile IDs");
        using var tracks=new StreamWriter($"Travel/tracks{r}.csv");
        tracks.WriteLine("route,slot,heading,t,x,y,z,m,work,cell");
        using var runs=new StreamWriter($"Travel/runs{r}.csv");
        runs.WriteLine("route,slot,heading,distance,work,firstExit,stalled,arrival,latitude");
        float travel=0;
        void Travel(string mode,int slot,float degrees,float seconds,bool sprint)
        {
            var spawn=slot==0 ? start :
                (start+Quaternion.AngleAxis((slot-1)*360f/7,start)*east*(1.45f/r)).normalized;
            // A transfer keeps the shift odometer. Here each route starts a fresh trial.
            typeof(SurfaceSession).GetProperty("TrialMetres",Private).SetValue(s,0f);
            Land.Invoke(s,new object[]{spawn});
            Vector3 direction=Quaternion.AngleAxis(degrees,spawn)*Vector3.Cross(Vector3.up,spawn).normalized;
            if (mode=="shore") s.FaceTrialDestination();
            else Heading.SetValue(s,direction);
            float length=0, work=0, firstExit=-1,stalled=0,arrival=-1;
            Vector3 old=s.Feet;
            Check(ice.CanStand(spawn,old.magnitude),"spawn obstructed "+slot);
            void Sample(int frame)
            {
                var n=s.Feet.normalized;
                tracks.WriteLine($"{mode},{slot},{degrees:F3},{frame*Dt:F2},{n.x:F6},{n.y:F6},{n.z:F6},{length:F3},{work:F3},{TileAt(n)}");
            }
            Sample(0);
            for(int i=1;i<=Mathf.RoundToInt(seconds*Hz);i++)
            {
                if (mode=="lanes" && Mathf.Abs(old.normalized.y)>Mathf.Sin(14* Mathf.Deg2Rad))
                {
                    // When approaching either edge steer along the parallel.
                    var along=Vector3.Cross(Vector3.up,old.normalized).normalized;
                    Heading.SetValue(s,degrees>90 ? -along : along);
                }
                s.Walk(Vector2.up,Vector2.zero,Dt,false,sprint,false);
                var feet=s.Feet;
                float moved=Vector3.Distance(old.normalized,feet.normalized)*(old.magnitude+feet.magnitude)*.5f;
                if(moved<.002f)stalled+=Dt;
                length+=moved;
                if (ice.InBelt(feet))work+=Dt;
                else if(firstExit<0)firstExit=i*Dt;
                if(i%6==0)Sample(i);
                if(mode=="shore" && arrival<0 && (feet.normalized-coast).magnitude*r<1)
                    arrival=i*Dt;
                old=feet;
            }
            runs.WriteLine($"{mode},{slot},{degrees:F3},{length:F3},{work:F3},{firstExit:F3},{stalled:F3},{arrival:F3},{Mathf.Asin(s.Feet.normalized.y)*Mathf.Rad2Deg:F2}");
            Check(Mathf.Abs(s.TrialMetres-length)<.01f,"odometer");
            if(mode=="shore")
            {
                Check(arrival>0 && work>arrival,"lowland route");
                travel=arrival;
            }
        }
        for(int i=0;i<24;i++) Travel("sprint",0,i*15,30,true);
        Travel("walk",0,0,30,false);
        Travel("shore",0,yaw,45,true);
        float[] fan={0,180,30,150,55,125,15,165};
        for(int k=0;k<fan.Length;k++)
        {
            Travel("fan",k,fan[k],30,true);
            Travel("lanes",k,fan[k],30,true);
            Travel("group",k,0,30,true);
        }

        using var result=new StreamWriter($"Travel/land{r}.csv");
        result.WriteLine("radius,threshold,shoreYaw,shoreTime,scannerLimit,scannerLat,burner,lance,orbitalCells,removed");
        float Dig(FieldTool tool,float angle,float offset=0)
        {
            var local=(start*r+east*offset).normalized;
            Land.Invoke(s,new object[]{local});
            var spec=lab.Tool(tool);
            var axis=Quaternion.AngleAxis(angle,local)*Vector3.Cross(Vector3.up,local).normalized;
            var changed=new HashSet<int>();
            var look=Quaternion.AngleAxis(tool==FieldTool.Burner ? 81 : 58,Vector3.Cross(local,axis))*axis;
            for(int j=0;j<=300;j++)
            {
                var beam=tool==FieldTool.Burner ? Quaternion.AngleAxis(j*12,local)*look : look;
                var a=(SurfacePose)Pose.GetValue(s);
                if(ice.AimWater(a.Eye,beam,out _,out bool exposed,lab.Tool(FieldTool.Water))&&exposed)return j*Dt;
                if(ice.Aim(a.Eye,beam,out var hit,out bool can,spec.Reach)&&can)
                    ice.Thaw(hit,beam,Dt,changed,spec);
                vol.Flush(); Physics.SyncTransforms();
                s.Walk(Vector2.zero,Vector2.zero,Dt,false,false,false);
            }
            return -1;
        }
        float lance=Dig(FieldTool.Lance,0);
        byte[] map=vol.CaptureGlobe();
        Check(map!=null && OrbitalMelt.Valid(map,0),"missing mark");
        File.WriteAllBytes($"Travel/globe{r}.bin",map);
        double melted=vol.Removed;
        float burner=Dig(FieldTool.Burner,180,-5);
        Debug.Log($"QA R{r} travel {travel:F2} s lance {lance:F2} burner {burner:F2} orbital cells {map.Length/3}");
        result.WriteLine($"{r},{threshold:F2},{yaw:F3},{travel:F3},{straight:F2},{lat:F3},{burner:F3},{lance:F3},{map.Length/3},{melted:F3}");
        Orbit(p,map,r);
    }
}
#endif
