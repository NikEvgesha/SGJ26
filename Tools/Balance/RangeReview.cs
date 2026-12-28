#if UNITY_EDITOR
// Run in a disposable batch project, see task 028. Never enters a player's world.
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

public static class RangeReview
{
    const string Key="RangeReview.active";
    const BindingFlags Private=BindingFlags.NonPublic|BindingFlags.Instance;
    static int frame,index,delay;
    static readonly int[] Radii={90,105,120,150};
    static PlanetLayout original,copy;
    static string baseline;
    static readonly HashSet<string> ids=new();
    static readonly FieldInfo Active=typeof(PlanetLayout).GetField("active",BindingFlags.Static|BindingFlags.NonPublic);
    static readonly MethodInfo Land=typeof(SurfaceSession).GetMethod("Land",Private);
    static readonly FieldInfo Heading=typeof(SurfaceSession).GetField("heading",Private);
    static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
    const int Hz=30;
    const float Dt=1f/Hz;
    static void Check(bool value,string message) { if (!value) throw new Exception(message); }

    public static void Run()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Batch mode only");
        if (WorldSave.Preview) throw new InvalidOperationException("Use the normal map, without a preview launcher");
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
        int radius=Radii[index];
        copy=original.CopyAtRadius(radius);
        Active.SetValue(null,copy);
        // This test swaps a map inside one process, unlike a regular launch.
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
                WorldSave.Folder=Path.GetFullPath("RangeWorlds");
                original=PlanetLayout.Active;
                Check(!original.IsTrial,"start without command-line presets");
                ids.Add(baseline=original.Revision);
                LandingSitesTests.Run();
                ClubTests.Run();
                StationScene.CheckRoutes();
                FirstTreeTests.Run();
                PlanetIce.CheckWaterScanBelt();
                var ex=Expedition.Open(); ex.enabled=false;
                var link=ex.Link;
                link.Go(Stage.Hub); link.Arrive();
                Check(link.SetAboard(true,new(1.385f,1.53f,-1.09f)),"board");
                link.Go(Stage.Planet);
                Directory.CreateDirectory("Range");
                Load();return;
            }
            if (--delay>0) return;
            var s=Object.FindFirstObjectByType<SurfaceSession>();
            s.enabled=false;
            Physics.SyncTransforms();
            Measure(s,s.GetComponent<Planet>());
            Check(!EditorUtility.IsDirty(original) && original.Revision==baseline,"changed source");
            if (++index==Radii.Length)
            {
                Debug.Log("QA PASS flight routes");
                Finish(0);
            }
            else Load();
        }
        catch (Exception e) {Debug.LogError("QA FAIL "+e); Finish(1);}
    }

    static void Measure(SurfaceSession s,Planet p)
    {
        CultureInfo.CurrentCulture=Inv;
        var sites=p.Sites;
        var marks=(SurfaceLandmarks)typeof(SurfaceSession).GetField("landmarks",Private).GetValue(s);
        int r=(int)p.Radius;
        var ice=p.Ice;
        Check(r==Radii[index] && sites.BaseCount==4 && ice.Volume.Removed==0,"trial setup");
        var lab=Expedition.Current.Link.Lab;
        ClubTests.Fund(lab,2500);
        var grid=PlanetLayout.Grid();
        var normals=grid.Select(t=>t.Center.normalized).ToArray();
        int[] targets={2154,2154,1519,1534};
        int[] split={1519,1518,1530,1540};
        var picker=p.GetComponent<MeshCollider>();
        var tiles=new List<int>();
        foreach (var t in grid) for (int n=0;n<t.Corners.Length;n++) tiles.Add(t.Index);
        int Cell(Vector3 up)
        {
            var origin=p.transform.TransformPoint(up*r*3);
            if (!picker.Raycast(new Ray(origin,-p.transform.TransformDirection(up)),out var hit,3*r))
                throw new Exception("ray missed terrain");
            return tiles[hit.triangleIndex];
        }
        Vector3 Spawn(int site,int k)
        {
            marks.MoveTo(site);
            var up=LandingSites.Slot(sites.Normal(site),sites.Look(site),k,r);
            Land.Invoke(s,new object[]{up});
            Check(ice.CanStand(up,s.Feet.magnitude) && ice.InBelt(up) && s.NearPad,"bad spawn "+site+"/"+k);
            return up;
        }
        void Face(Vector3 at) => Heading.SetValue(s,Vector3.ProjectOnPlane(at,s.Feet.normalized).normalized);
        void Step() => s.Walk(Vector2.up,Vector2.zero,Dt,false,true);
        Vector3 East(Vector3 n) => Vector3.Cross(Vector3.up,n).normalized;
        using var runs=new StreamWriter($"Range/legs{r}.csv");
        runs.WriteLine("radius,site,anchor,slot,sprint,mode,goal,turn,arrive3,arrive1,exit,closest,back,scan12,scan24,scan_distance");
        using var paths=new StreamWriter($"Range/paths{r}.csv");
        paths.WriteLine("radius,site,slot,mode,t,surface_m,active_s,tile");
        using var bearings=new StreamWriter($"Range/bearings{r}.csv");
        bearings.WriteLine("radius,site,anchor,slot,heading_deg,active_s,first_exit_s");
        double threshold=(double)typeof(IceVolume).GetField("totalVolume",Private).GetValue(ice.Volume)*IceOcean.UnlockFraction;
        void Sea(bool open)
        {
            ice.Volume.Removed=open ? threshold+.001 : 0;
            p.SetEquatorMelt(open ? ice.Volume.MeltFraction : 0);
        }

        // "look" retains the shipped camera's yaw. "aim" gives each player one
        // exact turn at spawn. A transfer gets an independent, fixed target.
        void Leg(int site,int k,string mode,int goal)
        {
            var spawn=Spawn(site,k);
            var target=normals[goal];
            float turn=Vector3.SignedAngle((Vector3)Heading.GetValue(s),Vector3.ProjectOnPlane(target,spawn),spawn);
            if (mode!="look") Face(target);
            float scan=-1;
            bool shortScan=false,longScan=false;
            if (mode=="aim" && lab.Level(Research.Sprint)==0)
            {
                Sea(true);
                Check(p.CurrentWaterRadius>0,"sea inactive");
                shortScan=ice.FindWater(s.Feet,12,out _);
                longScan=ice.FindWater(s.Feet,24,out _);
                if (ice.FindWater(s.Feet,400,out var at)) scan=Vector3.Distance(s.Feet,at);
                Sea(false);
            }
            float wide=-1,arrive=-1,leave=-1,closest=1000,back=-1;
            for(int i=0;i<=48*Hz;i++)
            {
                var n=s.Feet.normalized;
                float d=Vector3.Distance(n,target)*r;
                if (d<closest) closest=d;
                if (leave<0 && !ice.InBelt(n)) leave=i*Dt;
                if (d<=3 && wide<0) wide=i*Dt;
                if (d<=1) {arrive=i*Dt;break;}
                if (i>0 && d>closest+1.5f) break;
                Step();
            }
            if(mode!="look")
            {
                Check(arrive>=0,"missed target "+r+" "+mode+" "+site+"/"+k+" "+goal+" distance="+closest);
                Face(marks.Pad);
                for(int i=0;i<=48*Hz;i++)
                {
                    if (s.NearPad) {back=i*Dt;break;}
                    Step();
                }
                Check(back>=0,"missed pad "+r+" "+site+"/"+k);
            }
            runs.WriteLine($"{r},{site},{sites.Tile(site)},{k},{lab.Level(Research.Sprint)},{mode},{goal},{turn:F2},{wide:F3},{arrive:F3},{leave:F3},{closest:F2},{back:F3},{(shortScan?1:0)},{(longScan?1:0)},{scan:F2}");
        }
        void Explore(int site,int slot,string mode)
        {
            var n=Spawn(site,slot);
            int side=(slot%2==0 || mode=="group") ? 1 : -1;
            var course=East(n)*side;
            if(slot>=2 && mode!="group")
            {
                // Both flanks turn toward the middle of the working belt.
                var along=Vector3.ProjectOnPlane(n.y<0 ? Vector3.up : Vector3.down,n).normalized;
                course=(course*Mathf.Cos(30*Mathf.Deg2Rad)+along*.5f).normalized;
            }
            Heading.SetValue(s,course);
            float active=0,baseMetres=s.TrialMetres;
            for(int i=0;i<=20*Hz;i++)
            {
                if(i%6==0)paths.WriteLine($"{r},{site},{slot},{mode},{i*Dt:F1},{s.TrialMetres-baseMetres:F3},{active:F3},{(ice.InBelt(n)?Cell(n):-1)}");
                if(i==20*Hz) break;
                if(mode=="spread" && Mathf.Abs(n.y)>Mathf.Sin(14*Mathf.Deg2Rad))
                    Heading.SetValue(s,East(n)*side);
                Step();n=s.Feet.normalized;
                if(ice.InBelt(n))active+=Dt;
            }
        }
        void Bearing(int site,int slot,int deg)
        {
            var up=Spawn(site,slot);
            Heading.SetValue(s,Quaternion.AngleAxis(deg,up)*East(up));
            float active=0,exit=-1;
            for(int i=1;i<=Hz*10;i++)
            {
                Step();
                if (ice.InBelt(s.Feet)) active+=Dt;
                else if(exit<0) exit=i*Dt;
            }
            bearings.WriteLine($"{r},{site},{sites.Tile(site)},{slot},{deg},{active:F3},{exit:F3}");
        }
        void RunSite(int site,bool candidate=false)
        {
            for(int k=0;k<4;k++)
            {
                Leg(site,k,"aim",targets[site]);
                if(site==2) Leg(site,k,"separate",split[k]);
                if(lab.Level(Research.Sprint)>0)continue;
                Leg(site,k,"look",targets[site]);
                if(!candidate)
                {
                    if(site==2 || site==3)Leg(site,k,"land",site==2 ? 2461 : 275);
                    Explore(site,k,"group"); Explore(site,k,"spread");
                }
                for(int a=0;a<360;a+=15)Bearing(site,k,a);
            }
        }

        // Replace the third site's tuple only on a disposable copy, retaining
        // the runtime safety survey and the actual shuttle's four landing legs.
        var records=((int tile,Vector3 up,Vector3 forward,Vector3 look,string name,string hint)[])
            typeof(LandingSites).GetField("sites",Private).GetValue(sites);
        var originalSite=records[2];
        void Candidate(int tile,float yaw)
        {
            var surveyType=typeof(LandingSites).GetNestedType("Survey",BindingFlags.NonPublic);
            var survey=Activator.CreateInstance(surveyType,BindingFlags.Public|Private,null,
                new object[]{copy,grid,copy.BuildHeights(grid)},Inv);
            var up=normals[tile];
            var forward=Quaternion.AngleAxis(yaw,up)*East(up);
            var look=Vector3.ProjectOnPlane(normals[1519],up).normalized;
            bool safe=(bool)surveyType.GetMethod("Safe",Private).Invoke(survey,new object[]{tile,up,forward,look});
            if(!safe){Debug.Log($"QA candidate {tile} rejected by terrain survey");return;}
            Check(Enumerable.Range(0,4).Where(i=>i!=2).All(i=>Vector3.Dot(sites.Normal(i),up)<=.91f),"spacing");
            records[2]=(tile,up,forward,look,"Test","Test");
            try { RunSite(2,true); }
            finally { records[2]=originalSite; }
        }
        for(int level=0;level<2;level++)
        {
            if(level==1)Check(lab.Buy(Research.Sprint,0),"sprint I");
            for(int i=0;i<4;i++)RunSite(i);
            if(r==120){ Candidate(1480,-80); Candidate(394,72); }
        }
        Spawn(0,0);
        ClubTests.Fund(lab,0);
        Debug.Log($"QA R{r} arrivals and exploration complete");
        RangeWork.Measure(p);
        Debug.Log($"QA R{r} local work complete");
    }
}
#endif
