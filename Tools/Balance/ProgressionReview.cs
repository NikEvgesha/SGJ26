#if UNITY_EDITOR
// Place under Assets (outside Editor folders) in a disposable project copy.
// Run with -batchmode -executeMethod ProgressionReview.Run. The runner exits Unity.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using LittlePlanet.PlanetSystem;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object=UnityEngine.Object;
using Stage=LittlePlanet.PlanetSystem.Stage;

public static class ProgressionReview
{
    const string Active="ProgressionReview.active";
    static int frame, trial;

    public static void Run()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Requires an isolated batch session");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        EditorSceneManager.playModeStartScene=null;
        SessionState.SetBool(Active,true);
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod]
    static void Watch() => EditorApplication.update+=Frame;

    static void Finish(int status)
    {
        SessionState.SetBool(Active,false);
        EditorApplication.Exit(status);
    }

    static void Frame()
    {
        if (!SessionState.GetBool(Active,false) || !EditorApplication.isPlaying || !Application.isPlaying) return;
        try
        {
            if (++frame==7)
            {
                WorldSave.Folder=Path.GetFullPath("TestWorlds");
                ClubTests.Run();
                var ex=Expedition.Open();
                ex.enabled=false;
                var link=ex.Link;
                link.Go(Stage.Hub);
                link.Arrive();
                link.SetAboard(true,new(1.385f,1.53f,-1.09f));
                link.Go(Stage.Planet);
                UnityEngine.SceneManagement.SceneManager.LoadScene("SampleScene");
            }
            if (frame<19) return;
            var session=Object.FindFirstObjectByType<SurfaceSession>();
            session.enabled=false;
            Physics.SyncTransforms();
            Probe(session.GetComponent<Planet>());
            if (++trial==8 || (trial==1 && Array.IndexOf(Environment.GetCommandLineArgs(),"-scannerOnly")>=0))
            {
                Debug.Log("QA PASS");
                Finish(0);
            }
        }
        catch (Exception e)
        {
            Debug.LogError("QA FAIL "+e);
            Finish(2);
        }
    }

    static void Probe(Planet p)
    {
        var original=p.Ice;
        if (trial==0) p.transform.Find("Snow mantle").gameObject.SetActive(false);
        T Read<T>(string field)=>(T)typeof(PlanetIce).GetField(field,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(original);
        var up=p.Landing;
        using var csv=new StreamWriter($"Progression{trial}.csv");
        csv.WriteLine("crew,shift,seconds,ice,kg,science,balance,order,volume,biomass");
        foreach (int count in new[]{1,2,4})
        {
            using var ice=new PlanetIce(p,Read<List<Vector3>>("surface"),Read<List<int>>("triangles"),
                Mathf.Rad2Deg*Mathf.Asin(Read<float>("latitudeLimit")),Read<float>("thickness"),Read<float>("seconds"),0,null);
            var vol=ice.Volume;
            p.BiomassKg=0;
            Physics.SyncTransforms();
            var lab=new CrewResearch();
            var dirty=new HashSet<int>();
            var crew=new Dictionary<ulong,SurfacePose>();
            var agents=new SurfacePose[count];
            var falling=new float[count];
            int lance=0,water=0,duo=0,scanner=0,totalSec=0,oldCash=0;
            bool save=trial==4,prior=trial==5,explore=trial==6;
            bool scan=trial==0 && PlanetLayout.Active.HasWater;
            for (int day=1;day<=60 && (duo==0 || (scan && scanner==0));day++)
            {
                // In the legacy price comparison keep the original unspecialised walking pattern.
                var tool=prior && lance!=0 ? new HeatTool(.81f,3.8f,1) : lab.Tool(lab.DefaultTool);
                var spray=lab.Tool(FieldTool.Water);
                int seconds=30+CrewResearch.ExtraSeconds*lab.Level(Research.Duration);
                double before=vol.Removed;
                float start=p.BiomassKg;
                totalSec+=seconds;
                var stats=new ShiftStats();
                for (int k=0;k<count;k++)
                {
                    var spawn=(up+Quaternion.AngleAxis((k-1)*360f/7,up)*Vector3.Cross(Vector3.up,up).normalized*(k==0?0:1.45f/124)).normalized;
                    agents[k]=new SurfacePose{up=spawn,height=ice.Ground(spawn)};
                    falling[k]=0;
                }
                for (int i=0;i<seconds*30;i++)
                {
                    const float dt=1f/30;
                    float s=i*dt;
                    for (int k=0;k<count;k++)
                    {
                        ref var a=ref agents[k];
                        bool plant=!lab.HasDuo && lab.HasWater && (count==1||k%2==1);
                        float cycle=plant ? 4.6f : lab.HasLance?4.9f:4f;
                        float offset=s-(explore ? 5 : 1.8f)-.28f*k;
                        float phase=offset%cycle;
                        int quadrant=(int)(offset/cycle);
                        float yaw=8+(day*71+k*143+(trial>=4?0:trial*37))%164;
                        int sign=k%2==0?1:-1;
                        var along=Vector3.Cross(Vector3.up,a.up).normalized*sign;
                        var axis=Quaternion.AngleAxis(sign*yaw,a.up)*along;
                        bool firing=offset>=0&&phase>=1.25f;
                        bool pause=explore&&s%8>5.7f;
                        bool jump=!firing&&phase<.14f&&offset>0&&i%4==0&&lab.HasLance;

                        // After combining both modes, sprint clear of the depleted landing site.
                        bool sprint=lab.HasDuo && s<4.8f;
                        if (sprint) { firing=false; jump=i%20==0; }
                        float speed=FpsInput.Speed(sprint,0,lab.SprintFactor);
                        a.height=ice.Move(ref a.up,a.height,firing?Vector3.zero:axis*(2.45f*dt*speed),dt,ref falling[k],jump);
                        float pan=plant ? 38f*(quadrant%3-1) : 79*Mathf.Sin(1.6f*(phase-1.25f)+quadrant);
                        var aimed=Quaternion.AngleAxis(82+pan,a.up)*axis;
                        float pitch=plant ? 60 : 42+12*Mathf.Sin(phase*2.5f);
                        a.look=Quaternion.AngleAxis(pitch,Vector3.Cross(a.up,aimed))*aimed;
                        if(k>0)crew[(ulong)k]=a;
                        if(!firing||pause) continue;
                        if(ice.Aim(a.Eye,a.look,out var hit,out var allowed,tool.Reach)&&allowed)
                           stats.Credit((ulong)k,ice.Thaw(hit,a.look,dt,dirty,tool));
                        else if(plant&&ice.AimWater(a.Eye,a.look,out var floor,out var fertile,spray)&&fertile)
                           stats.CreditGrowth((ulong)k,ice.Irrigate(floor,dt,dirty,spray));
                    }
                    if (i%3==0) vol.Settle(agents[0],crew,dirty);
                    dirty.Clear();
                    vol.Flush();
                    Physics.SyncTransforms();
                }

                int forecast=stats.ExpectedScience(lab);
                lab.Settle((float)(vol.Removed-before),p.BiomassKg-start,(float)vol.Removed);
                int earned=lab.BaseReward+lab.BonusReward;
                if (Math.Abs(earned-forecast)>1) throw new Exception("Forecast");
                Research? order=lab.Recommended(p.BiomassKg);
                if (trial==7 && order==Research.Bonus && lab.Level(Research.Duration)==0) order=Research.Duration;
                if (prior)
                {
                    // Price-only baseline, no irrigation or ranks. Multiple licences per visit allowed.
                    earned=Mathf.RoundToInt(10*lab.Melted);
                    oldCash+=earned;
                    if (lance==0 && oldCash>=35) { lance=day;oldCash-=35; }
                    if (water==0 && oldCash>=25 && vol.Removed>=8) { water=day;oldCash-=25; }
                    if (lance>0 && water>0 && oldCash>=80 && vol.Removed>=20) { duo=day;oldCash-=80; }
                    order=null;
                }
                else if (save && order is not (Research.Lance or Research.Water or Research.Duo)) order=null;
                if (scan && lab.HasDuo)
                    order=lab.SurveyUpgrade(vol.GlobalMeltFraction>=IceOcean.UnlockFraction);
                if (order is Research item && !lab.Buy(item,lab.Level(item),p.BiomassKg)) throw new Exception("Order");
                if (order==Research.Lance) lance=day;
                if (order==Research.Water) water=day;
                if (order==Research.Duo) duo=day;
                if (order==Research.Scanner) scanner=day;
                string bought=prior ? ((lance==day?"Lance ":"")+(water==day?"Water ":"")+(duo==day?"Duo":"")).Trim() : order.ToString();
                csv.WriteLine(FormattableString.Invariant($"{count},{day},{seconds},{lab.Melted:F3},{lab.Grown:F3},{earned},{(prior?oldCash:lab.Science)},{bought},{vol.Removed:F3},{p.BiomassKg:F3}"));
                csv.Flush();
            }
            if (duo==0 || lance==0 || water==0 || (scan && scanner==0)) throw new Exception("No unlock");
            Debug.Log($"QA trial {trial} crew {count} {lance}/{water}/{duo} scanner={scanner} seconds={totalSec}");
        }
    }
}
#endif
