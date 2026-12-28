#if UNITY_EDITOR
// Copy to Assets outside Editor in a disposable project and run with
// -batchmode -force-d3d11 -executeMethod PolarReview.Run (without -quit).
// The staged wallet and milestones below are fixtures, not campaign data.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using LittlePlanet.PlanetSystem;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;
using Stage=LittlePlanet.PlanetSystem.Stage;

public static class PolarReview
{
    const string Key="PolarReview.active";
    const BindingFlags Members=BindingFlags.NonPublic|BindingFlags.Instance;
    const int North=LandingSites.North, South=LandingSites.South;
    static readonly Vector3 Desk=StationView.Terminal+StationView.TerminalAngle*Vector3.back;
    static int frame,arrived;
    static StationScene station;
    static void Check(bool ok,string hint)
    {
        if (!ok) throw new InvalidOperationException("Polar test: "+hint);
    }

    public static void Run()
    {
        Check(Application.isBatchMode && !WorldSave.Preview && !PlanetLayout.Active.IsTrial,"regular map in batch mode");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        EditorSceneManager.playModeStartScene=null;
        SessionState.SetBool(Key,true);
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod] static void Watch()=>EditorApplication.update+=Update;
    static void Finish(int code)
    {
        SessionState.SetBool(Key,false);
        EditorApplication.Exit(code);
    }

    static void Update()
    {
        if (!SessionState.GetBool(Key,false) || !EditorApplication.isPlaying || !Application.isPlaying) return;
        try
        {
            frame++;
            if (frame==7)
            {
                WorldSave.Folder=Path.GetFullPath("Polar/Worlds");
                Directory.CreateDirectory("Polar");
                LandingSitesTests.Run();
                foreach(int count in new[]{2,4,8}) CheckCrew(count);
                var run=Expedition.Open();
                run.enabled=false;
                run.Link.Go(Stage.Hub);
                UnityEngine.SceneManagement.SceneManager.LoadScene("SampleScene");
            }
            if (frame==24) Boarding();
            if (frame<=24) return;
            var ex=Expedition.Current;
            var link=ex.Link;
            Check(frame<6500 && link.Target==Stage.Planet,"timed out waiting for surface");
            if (!link.Running || ex.InFlight) return;
            var p=ex.Surface;
            var session=p.GetComponent<SurfaceSession>();
            if (p.LandingIndex!=link.LandingIndex || session.InFlight || !session.Ready || ++arrived<5) return;
            int site=link.LandingIndex;
            Check(site==(link.Transferred ? South : North),"arrival ID");
            Check(session.NearPad && Vector3.Distance(session.Feet.normalized,p.Landing)<.001f,"arrival distance");
            var sites=p.Sites;
            Check(p.Ice.InBelt(p.Landing),"polar heat enabled");
            for(int k=0;k<PlanetSteamSession.PlayerLimit;k++)
            {
                var u=LandingSites.Slot(p.Landing,sites.Look(site),k,p.Radius);
                float y=p.Ice.Ground(u);
                Check(p.Ice.CanStand(u,y) && p.Ice.InBelt(u) && Vector3.Distance(u*y,session.ShuttlePad)<=9,
                    "can board at site "+site+" slot "+k);
            }
            if(!link.Transferred) Screenshot("Drones",session.View);
            FieldTools(p,link);
            if (!link.Transferred)
            {
                Check(link.PlotCourse(South) && link.Transfer(session.Gathered()),"transfer to south");
                arrived=0;
                return;
            }
            Check(!link.PlotCourse(North),"single transfer per shift");
            p.Ice.Volume.TestCliffs(sites.Tile(South));
            Debug.Log("QA PASS polar sites, boarding, saved route, movement, tools and south transfer");
            Finish(0);
        }
        catch(Exception e) {Debug.LogError("QA FAIL "+e); Finish(1);}
    }

    static void Prepare(ExpeditionLink link)
    {
        ClubTests.Fund(link.Lab,30000);
        link.Lab.RestoreVolume(42410);
        link.Progress=new PlanetProgress(.10f,20,38000,.05f);
        foreach(var item in new[]{Research.Lance,Research.Water,Research.Duo,Research.Scanner,
            Research.ThermalFleet,Research.SeederFleet,Research.Climate,Research.Navigation,Research.Navigation,
            Research.Transfer,Research.DuoRadius,Research.DuoReach,Research.DuoPower,Research.LanceRadius})
            Check(link.PurchaseAt(item,Desk),"prepare "+item);
        Check(link.OpenSites==3 && !link.CanPurchase(Research.Poles),"navigation gate");
        Check(link.PurchaseAt(Research.Navigation,Desk) && link.OpenSites==4 && !link.CanPurchase(Research.Navigation),
            "regular routes");
        link.Progress=new PlanetProgress(.099f,20,38000,.05f);
        Check(!link.CanPurchase(Research.Poles),"ice gate");
        link.Progress=new PlanetProgress(.10f,20,38000,.049f);
        Check(!link.CanPurchase(Research.Poles),"green gate");
        link.Progress=new PlanetProgress(.10f,20,38000,.05f);
        Check(link.CanPurchase(Research.Poles),"threshold");
    }

    static void Unlock(ExpeditionLink link)
    {
        int balance=link.Lab.Science;
        Check(link.PurchaseAt(Research.Poles,Desk) && link.Lab.Science==balance && link.OpenSites==6 &&
            !link.CanPurchase(Research.Poles),"unlock both poles once");
    }

    static void CheckCrew(int count)
    {
        double time=1;
        var wire=new ClubTests.Wire{LocalPeerId=1};
        using var host=new ExpeditionLink(wire,()=>time);
        var guests=new List<ExpeditionLink>();
        try
        {
            for(ulong id=2;id<=(ulong)count;id++)
            {
                var client=new ClubTests.Wire{LocalPeerId=id,Other=wire};
                wire.Guests.Add(id,client);
                guests.Add(new ExpeditionLink(client,()=>time));
            }
            host.Tick();
            host.Arrive();
            host.Tick();
            foreach(var g in guests){g.Arrive();g.Tick();}
            Prepare(host);
            Check(host.SetAboard(true,StationView.Hatch) && !host.SelectLanding(North) &&
                host.SetAboard(false,StationView.Hatch),"locked in hub");
            Unlock(host);
            Check(host.SetAboard(true,StationView.Hatch) && host.SelectLanding(North) &&
                !host.SelectLanding(6),"north selected");
            host.Tick();
            foreach(var g in guests)
            {
                Check(g.LandingIndex==North && g.OpenSites==6 && g.SetAboard(true,StationView.Hatch) &&
                    !g.SelectLanding(South),"guest route");
                g.Tick();
            }
            Check(host.CanLaunch,"ready");
            host.Go(Stage.Planet);
            host.Arrive();
            host.ConfirmLanding();
            host.Tick();
            foreach(var g in guests){g.Arrive();g.ConfirmLanding();g.Tick();}
            host.Tick();
            Check(host.Running && host.PlotCourse(South) && !host.Transfer(count-1),"whole crew required");
            host.Tick();
            foreach(var g in guests) Check(g.Running && g.Course==South,"south announced");
            time+=4;
            Check(host.Transfer(count),"all aboard");
            host.Tick();
            foreach(var g in guests) Check(g.Transferred && g.LandingIndex==South && g.Course<0,"guest arrival");
            Debug.Log($"QA PASS polar courses crew={count}");
        }
        finally {foreach(var g in guests)g.Dispose();}
    }

    static T Get<T>(string name)=>(T)typeof(StationScene).GetField(name,Members).GetValue(station);
    static void Call(string name)=>typeof(StationScene).GetMethod(name,Members).Invoke(station,null);

    static void Boarding()
    {
        station=Object.FindFirstObjectByType<StationScene>();
        var ex=Expedition.Current;
        var link=ex.Link;
        Prepare(link);
        Check(!ex.Surface.Ice.InBelt(link.Sites.Normal(North)),"locked northern ice");
        typeof(StationScene).GetField("deckEye",Members).SetValue(station,StationView.Hatch);
        Call("ToggleBoarding");
        Call("Walk");
        Check(Get<RectTransform>("boarding").gameObject.activeSelf && !Get<RectTransform>("footHud").gameObject.activeSelf &&
            Get<TMPro.TMP_Text>("deckHint").text=="На борту челнока","boarding UI");
        RectTransform Tile(int item)=>(RectTransform)Get<RectTransform>("destinations").Find(link.Sites.Name(item));
        Check(Tile(North).GetComponent<Button>()==null && Tile(South).GetComponent<Button>()==null,"locked buttons");
        Screenshot("Locked");
        Call("ToggleBoarding");
        Unlock(link);
        Call("ToggleBoarding");
        Call("Walk");
        Tile(South).GetComponent<Button>().onClick.Invoke();
        Call("UpdateBoarding");
        Check(link.LandingIndex==South,"south button");
        Get<RectTransform>("destinations").Find("Site "+North).GetComponent<Button>().onClick.Invoke();
        Call("UpdateBoarding");
        Check(link.LandingIndex==North,"north marker");
        Screenshot("North");
        var chart=Get<LandingChart>("landingChart");
        Check(chart.Global && chart.canvasRenderer.GetMesh().vertexCount>13000,"world chart");
        // A valid snapshot header for this isolated save/load fixture only.
        var header=new byte[16];
        BitConverter.GetBytes((double)link.Lab.TotalMelted).CopyTo(header,8);
        WorldSave.Store(link,header);
        var save=WorldSave.Load(out bool backup);
        Check(!backup && save!=null && save.Lab.Destination==North &&
            save.Lab.Level(Research.Poles)==1,"disk route");
        ex.SelectTool(FieldTool.Duo);
        ex.enabled=true;
        link.Go(Stage.Planet);
    }

    static void FieldTools(Planet planet,ExpeditionLink link)
    {
        var ice=planet.Ice;
        var heat=link.Lab.Tool(FieldTool.Duo);
        var water=link.Lab.Tool(FieldTool.Duo,true);
        float height=ice.Ground(planet.Landing);
        var eye=planet.Landing*(height+PlanetIce.EyeHeight);
        var aim=(planet.Sites.Look(link.LandingIndex)*.32f-planet.Landing).normalized;
        var dirty=new HashSet<int>();
        double cut=0;
        float kg=0;
        Physics.SyncTransforms();
        for(int frame=0;frame<90;frame++)
        {
            if(ice.Aim(eye,aim,out var hit,out var allowed,heat.Reach) && allowed)
                cut+=ice.Thaw(hit,aim,1f/30,dirty,heat);
            else if(ice.AimWater(eye,aim,out var bed,out var dry,water) && dry)
            {
                kg+=ice.Irrigate(bed,1f/30,dirty,water);
                if(kg>0) break;
            }
            ice.Volume.Flush();
            Physics.SyncTransforms();
        }
        ice.Volume.Flush();
        Check(cut>0 && kg>0,"polar tool output "+link.LandingIndex);
        Debug.Log($"QA polar site={link.LandingIndex} tile={planet.Sites.Tile(link.LandingIndex)} ice={cut:F2} dry={kg:F2}");
    }

    static void Screenshot(string name,Camera surface=null)
    {
        const int w=1600,h=900;
        var root=surface ? null : Get<RectTransform>("canvas");
        var canvas=root ? root.GetComponent<Canvas>() : null;
        var cam=surface ? surface : Get<StationView>("view").Camera;
        var target=RenderTexture.GetTemporary(w,h,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Default,4);
        var output=RenderTexture.GetTemporary(w,h,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
        var previous=RenderTexture.active;
        var cameraTarget=cam.targetTexture;
        var image=new Texture2D(w,h,TextureFormat.RGB24,false);
        try
        {
            const float distance=.91f;
            cam.targetTexture=target;
            cam.aspect=(float)w/h;
            if (canvas)
            {
                canvas.renderMode=RenderMode.WorldSpace;
                canvas.worldCamera=cam;
                root.sizeDelta=new Vector2(w,h);
                root.SetPositionAndRotation(cam.transform.position+cam.transform.forward*distance,cam.transform.rotation);
                root.localScale=Vector3.one*(2*distance*Mathf.Tan(.5f*cam.fieldOfView*Mathf.Deg2Rad)/h);
                Canvas.ForceUpdateCanvases();
            }
            cam.Render();
            Graphics.Blit(target,output);
            RenderTexture.active=output;
            image.ReadPixels(new Rect(0,0,w,h),0,0);
            image.Apply();
            File.WriteAllBytes("Polar/"+name+".png",image.EncodeToPNG());
        }
        finally
        {
            cam.targetTexture=cameraTarget;
            cam.ResetAspect();
            RenderTexture.active=previous;
            RenderTexture.ReleaseTemporary(target);
            RenderTexture.ReleaseTemporary(output);
            Object.Destroy(image);
            if(canvas) canvas.renderMode=RenderMode.ScreenSpaceOverlay;
        }
    }
}

namespace LittlePlanet.PlanetSystem
{
    internal sealed partial class IceVolume
    {
        internal void TestCliffs(int tile)
        {
            RestoreBiome(tile,1);
            Flush();
            Physics.SyncTransforms();
            int checks=0;
            for(int i=0;i<blocks.Length;i++)
                if(i%3!=0 && across[i]<0) throw new Exception("unpaired exterior edge "+i);
            for(int id=offsets[tile];id<offsets[tile+1];id++)
            {
                if(across[id]<0) continue;
                ref var q=ref blocks[id];
                var mid=Column.Mix(id%3==1 ? q.a : q.d,id%3==1 ? q.b : q.a,1,2);
                var into=(mid.floor-blocks[offsets[tile]].a.floor).normalized;
                var ray=new Ray(root.transform.TransformPoint(mid.At(.5f*thickness)-into),
                    root.transform.TransformDirection(into));
                if(!cliffs.collider.Raycast(ray,out var hit,2) || Mathf.Abs(hit.distance-1)>.01f)
                    throw new Exception("open ice seam "+id);
                checks++;
            }
            if(checks<10) throw new Exception("missing cliff faces");
            Debug.Log("QA PASS paired ice boundaries, cliff rays="+checks);
        }
    }
}
#endif
