#if UNITY_EDITOR
// Copy under Assets outside Editor in a disposable project, run OceanReview.Run.
// The only injected volume is the boundary test. All campaign shifts start from
// untouched worlds and retain their own ice, soil, equipment and balance.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using LittlePlanet.PlanetSystem;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object=UnityEngine.Object;
using Stage=LittlePlanet.PlanetSystem.Stage;

public static partial class OceanReview
{
    // Optional extension in EndgameReview.cs. Without it the compiler removes
    // the call and the original nine ocean campaigns are unchanged.
    static partial void ReviewClimate(Planet p,ExpeditionLink link,int count,int site,int day,ref bool done);
    static partial void ReviewLateGame(Planet p,ExpeditionLink link,int count,int site,int day,ref bool done);
    const string Key="OceanReview.active";
    const int Hz=30;
    const BindingFlags Private=BindingFlags.NonPublic|BindingFlags.Instance;
    static readonly FieldInfo Ice=typeof(Planet).GetField("_ice",Private);
    static int frame,run;
    static void Check(bool ok,string message) { if(!ok) throw new Exception(message); }
    public static void Run()
    {
        Check(Application.isBatchMode && !WorldSave.Preview && !PlanetLayout.Active.IsTrial,"isolated standard project required");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        EditorSceneManager.playModeStartScene=null;
        SessionState.SetBool(Key,true);
        EditorApplication.EnterPlaymode();
    }
    [InitializeOnLoadMethod] static void Watch()=>EditorApplication.update+=Frame;
    static void Finish(int code)
    {
        SessionState.SetBool(Key,false);
        EditorApplication.Exit(code);
    }

    static void Frame()
    {
        if(!SessionState.GetBool(Key,false) || !EditorApplication.isPlaying || !Application.isPlaying) return;
        try
        {
            CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
            if(++frame==7)
            {
                WorldSave.Folder=Path.GetFullPath("OceanWorlds");
                Directory.CreateDirectory("Sea");
                var ex=Expedition.Open();
                ex.enabled=false;
                var link=ex.Link;
                link.Go(Stage.Hub);
                link.Arrive();
                Check(link.SetAboard(true,new(1.385f,1.53f,-1.09f)),"board");
                link.Go(Stage.Planet);
                UnityEngine.SceneManagement.SceneManager.LoadScene("SampleScene");
            }
            if(frame<19) return;
            var session=Object.FindFirstObjectByType<SurfaceSession>();
            session.enabled=false;
            var planet=session.GetComponent<Planet>();
            Physics.SyncTransforms();
            if(run==0) CheckThreshold(planet);
            var args=Environment.GetCommandLineArgs();
            int selected=Array.IndexOf(args,"-oceanRoute");
            int route=selected<0 ? run/3 : int.Parse(args[selected+1]);
            int crew=Array.IndexOf(args,"-oceanCrew");
            int count=crew<0 ? 1<<(run%3) : int.Parse(args[crew+1]);
            Check(crew<0 || selected>=0 && count is 1 or 2 or 4,"-oceanCrew needs -oceanRoute and crew 1/2/4");
            Campaign(planet,route,count);
            if(crew>=0 || ++run==(selected<0?9:3))
            {
                Debug.Log("QA PASS ocean campaigns");
                Finish(0);
            }
        }
        catch(Exception e) {Debug.LogError("QA FAIL "+e); Finish(1);}
    }

    static void CheckThreshold(Planet p)
    {
        var v=p.Ice.Volume;
        Check(p.Radius==120 && v.Removed==0 && PlanetLayout.Active.HasWater,"standard map");
        double total=(double)typeof(IceVolume).GetField("totalVolume",Private).GetValue(v);
        using var link=new ExpeditionLink(new ClubTests.Wire{LocalPeerId=1},()=>1);
        ClubTests.Fund(link.Lab,1000);
        foreach(int delta in new[]{-1,0,1})
        {
            v.Removed=total*IceOcean.UnlockFraction+delta*.01;
            p.SetEquatorMelt(v.MeltFraction);
            link.Progress=new PlanetProgress(v.GlobalMeltFraction,0,0);
            bool visible=delta>=0;
            Check((p.CurrentWaterRadius>0)==visible && link.Progress.HasWater==visible &&
                  link.CanPurchase(Research.Scanner)==visible,"water and scanner boundary "+delta);
            Check(FieldGuide.ScanGoal(link.Lab,v.GlobalMeltFraction).Contains(IceOcean.UnlockPercent+" %")!=visible,"scan goal");
        }
        v.Removed=0;
        p.SetEquatorMelt(0);
        Check(p.CurrentWaterRadius==0,"dry reset");
        Debug.Log($"QA ocean boundary total={total:F3} threshold={total*IceOcean.UnlockFraction:F3}");
    }
    static void Campaign(Planet p,int route,int count)
    {
        var original=p.Ice;
        var root=(GameObject)typeof(IceVolume).GetField("root",Private).GetValue(original.Volume);
        T Read<T>(string key)=>(T)typeof(PlanetIce).GetField(key,Private).GetValue(original);
        root.SetActive(false);
        try
        {
            using var ice=new PlanetIce(p,Read<List<Vector3>>("surface"),Read<List<int>>("triangles"),
                Mathf.Rad2Deg*Mathf.Asin(Read<float>("latitudeLimit")),Read<float>("thickness"),Read<float>("seconds"),0,null);
            Ice.SetValue(p,ice);
            p.BiomassKg=0;
            p.SetEquatorMelt(0);
            Physics.SyncTransforms();
            Simulate(p,route,count);
        }
        finally
        {
            Ice.SetValue(p,original);
            p.LandingIndex=0;
            p.BiomassKg=0;
            p.SetEquatorMelt(0);
            root.SetActive(true);
        }
    }

    static void Simulate(Planet p,int route,int count)
    {
        var ice=p.Ice;
        var volume=ice.Volume;
        using var csv=new StreamWriter($"Sea/sea{route}-{count}.csv");
        csv.WriteLine("route,crew,shift,site,seconds,ice_m3,growth_kg,science,balance,order,total_m3,biomass_kg,melt_pct,water,first_water_s");
        using var link=new ExpeditionLink(new ClubTests.Wire{LocalPeerId=1},()=>1);
        var lab=link.Lab;
        var dirty=new HashSet<int>();
        var others=new Dictionary<ulong,SurfacePose>();
        var agents=new SurfacePose[count];
        var falling=new float[count];
        var terminal=StationView.Terminal+StationView.TerminalAngle*Vector3.back;
        int sea=0,total=0,scanner=0,duo=0,site=0,known=1,seaSeconds=0;
        for(int day=1;day<=55;day++)
        {
            link.Go(Stage.Hub);
            link.Arrive();
            // Route 0 rotates unlocked landing sites, 1 repeats the old base,
            // 2 scouts from rotating sites with extra movement and pauses.
            if(route!=1) site=known<link.OpenSites ? link.OpenSites-1 : (site+1)%link.OpenSites;
            known=link.OpenSites;
            p.LandingIndex=site;
            var up=p.Landing;
            lab.Begin(p);
            for(int k=0;k<count;k++)
            {
                var spawn=LandingSites.Slot(up,p.Sites.Look(site),k,p.Radius);
                agents[k]=new SurfacePose{up=spawn,height=ice.Ground(spawn),tool=lab.DefaultTool};
                falling[k]=0;
            }
            int duration=link.Duration;
            var tool=lab.Tool(lab.DefaultTool);
            var spray=lab.Tool(FieldTool.Water);
            var stats=new ShiftStats();
            float first=0;
            const float dt=1f/Hz;
            for(int i=0;i<duration*Hz;i++)
            {
                float s=i*dt;
                for(int k=0;k<count;k++)
                {
                    ref var a=ref agents[k];
                    bool plant=!lab.HasDuo && lab.HasWater && (count==1||k%2==1);
                    float cycle=plant ? 4.6f : lab.HasLance ? 4.9f : 4f;
                    float offset=s-(route==2 ? 5 : 1.8f)-.28f*k;
                    float phase=offset%cycle;
                    int quadrant=(int)(offset/cycle);
                    float yaw=8+(day*71+k*143+(route==2?37:0))%164;
                    int sign=k%2==0 ? 1 : -1;
                    var along=Vector3.Cross(Vector3.up,a.up).normalized*sign;
                    var axis=Quaternion.AngleAxis(sign*yaw,a.up)*along;
                    bool firing=offset>=0 && phase>=1.25f;
                    bool jump=!firing && phase<.14f && offset>0 && i%4==0 && lab.HasLance;
                    bool sprint=lab.HasDuo && s<4.8f;
                    if(sprint){firing=false;jump=i%20==0;}
                    float speed=FpsInput.Speed(sprint,0,lab.SprintFactor);
                    a.height=ice.Move(ref a.up,a.height,firing ? Vector3.zero : axis*(2.45f*dt*speed),dt,ref falling[k],jump);
                    float pan=plant ? 38f*(quadrant%3-1) : 79*Mathf.Sin(1.6f*(phase-1.25f)+quadrant);
                    var aimed=Quaternion.AngleAxis(82+pan,a.up)*axis;
                    float pitch=plant ? 60 : 42+12*Mathf.Sin(phase*2.5f);
                    a.look=Quaternion.AngleAxis(pitch,Vector3.Cross(a.up,aimed))*aimed;
                    if(k>0) others[(ulong)k]=a;
                    if(!firing || (route==2 && s%8>5.7f)) continue;
                    if(ice.Aim(a.Eye,a.look,out var hit,out var allowed,tool.Reach) && allowed)
                        stats.Credit((ulong)k,ice.Thaw(hit,a.look,dt,dirty,tool));
                    else if(plant && ice.AimWater(a.Eye,a.look,out var floor,out var fertile,spray) && fertile)
                        stats.CreditGrowth((ulong)k,ice.Irrigate(floor,dt,dirty,spray));
                }
                if(i%3==0) volume.Settle(agents[0],others,dirty);
                dirty.Clear();
                volume.Flush();
                Physics.SyncTransforms();
                if(sea==0 && volume.GlobalMeltFraction>=IceOcean.UnlockFraction)
                {
                    sea=day;
                    first=(i+1)*dt;
                    seaSeconds=total+duration;
                }
            }
            total+=duration;
            p.SetEquatorMelt(volume.MeltFraction);
            link.Progress=new PlanetProgress(volume.GlobalMeltFraction,0,p.BiomassKg);
            Check(link.Progress.HasWater==(p.CurrentWaterRadius>0) && link.Progress.HasWater==(sea!=0),"water mismatch");
            int forecast=stats.ExpectedScience(lab);
            lab.Settle(p);
            int earned=lab.BaseReward+lab.BonusReward;
            Check(Math.Abs(forecast-earned)<=1,"reward mismatch");
            var order=StationScene.SuggestedUpgrade(link)?.item;
            if(order is Research item) Check(link.PurchaseAt(item,terminal),"rejected recommendation "+item);
            if(order==Research.Duo) duo=day;
            if(order==Research.Scanner) scanner=day;
            csv.WriteLine($"{route},{count},{day},{site},{duration},{lab.Melted:F3},{lab.Grown:F3},{earned},{lab.Science},{order},{volume.Removed:F3},{p.BiomassKg:F3},{volume.GlobalMeltFraction*100:F7},{(link.Progress.HasWater?1:0)},{first:F3}");
            csv.Flush();
            if(day%5==0 || day==sea) Debug.Log($"QA trial {route}/{count} day={day} ice={volume.Removed:F2} order={order} water={sea}");
            bool done=false;
            if (day==scanner) ReviewClimate(p,link,count,site,day,ref done);
            if (!done && day==scanner) ReviewLateGame(p,link,count,site,day,ref done);
            if (done) return;
            // A fast group may buy Duo and then the scanner before either
            // mobility rank. Keep playing to verify these offers return.
            if(scanner>0 && lab.Level(Research.Duration)>0 && lab.Level(Research.Sprint)>0) break;
        }
        Check(sea>0 && scanner>=sea && duo>0 && lab.Level(Research.Duration)>0 &&
              lab.Level(Research.Sprint)>0,"campaign timeout");
        Debug.Log($"QA route={route} crew={count} duo={duo} sea={sea} scanner={scanner} seconds={seaSeconds}");
    }
}
#endif
