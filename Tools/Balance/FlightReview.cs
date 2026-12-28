#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEngine.UI;
using System;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using System.IO;
using System.Reflection;
using LittlePlanet.PlanetSystem;
using Stage=LittlePlanet.PlanetSystem.Stage;
using Object=UnityEngine.Object;

// For a disposable copy of the project only. Run in batch mode with D3D11.
// Place in Assets (outside Editor) and pass -executeMethod FlightReview.Run.
// Test worlds and screen captures stay under that copy's QAWorlds and Final.
public static class FlightReview {
    static int joinStep; static float launch,back;static bool went,landed,came;static StationScene scene; static int step;
    static T Get<T>(string name)=>(T)typeof(StationScene).GetField(name,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(scene);
    static void Set(string name,object val)=>typeof(StationScene).GetField(name,BindingFlags.NonPublic|BindingFlags.Instance).SetValue(scene,val);
    static void Call(string name)=>typeof(StationScene).GetMethod(name,BindingFlags.NonPublic|BindingFlags.Instance).Invoke(scene,null);
    public static void Run(){
        if(!Application.isBatchMode || WorldSave.Preview || PlanetLayout.Active.IsTrial)
            throw new InvalidOperationException("Run in batch mode on the default map without a preview flag.");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        EditorSceneManager.playModeStartScene=null;
        SessionState.SetBool("field.qa",true);EditorApplication.EnterPlaymode();
    }
    [InitializeOnLoadMethod] static void Watch(){EditorApplication.update+=Frame;}
    static void Finish(int n){SessionState.SetBool("field.qa",false);EditorApplication.Exit(n);}
    static void Frame(){
        if(!SessionState.GetBool("field.qa",false)||!EditorApplication.isPlaying||!Application.isPlaying)return;
        try {
          ++step;
          if(step==7){
            WorldSave.Folder=Path.GetFullPath("QAWorlds");LandingSitesTests.Run();PlanetIce.CheckWaterScanBelt();FirstTreeTests.Run();ClubTests.Run();StationScene.CheckRoutes();Debug.Log("QA club and routes OK");
            var ex=Expedition.Open();ex.enabled=false;typeof(SuitStyle).GetField("active",BindingFlags.Static|BindingFlags.NonPublic).SetValue(null,new SuitStyle.Profile("Temporary.QA."+Guid.NewGuid()+".",0,false));ex.Link.Go(Stage.Hub);typeof(Expedition).GetField("ownsWorld",NonPub).SetValue(ex,true);
            UnityEngine.SceneManagement.SceneManager.LoadScene("SampleScene");
          }
          if(step==22){
            scene=Object.FindFirstObjectByType<StationScene>();
            view=Get<StationView>("view");cam=view.Camera;
            var club=Get<StationClub>("club");
            Get<ClubView>("pieces").Draw(club,-1,false,0);
            Debug.Log("QA start");
          }
          if(step==23){
            Set("deckEye",new Vector3(-.106f,1.53f,-1.741f));Call("PlaceDeckCamera");Call("OpenTerminal");Zoom(1);
            var link=Get<ExpeditionLink>("link");var lab=link.Lab;

            foreach(int size in new[]{2,4,8})CheckCrew(Expedition.Current.Surface,size);
            SetLab(1200,0);
            Set("shopTab",1);Call("ShowOffers"); UI("01shop");
            var pos=Get<Vector3>("deckEye");
            Call("CloseTerminal");Zoom(0);
            void Board(){
                Set("deckEye",StationView.Hatch);Call("ToggleBoarding");Assert(link.Aboard,"board");Call("ShowCrewStatus");Call("UpdateFlightPlan");
                Get<RectTransform>("footHud").gameObject.SetActive(false);
                Get<RectTransform>("boarding").gameObject.SetActive(true);Call("UpdateBoarding");
            }
            Board(); UI("02locked");Call("ToggleBoarding");
            Get<RectTransform>("boarding").gameObject.SetActive(false);
            Set("deckEye",pos);Call("PlaceDeckCamera");Call("OpenTerminal");Zoom(1);
            foreach(var upgrade in new[]{Research.Navigation,Research.Navigation,Research.Navigation,Research.Transfer,
                Research.IceRate,Research.ShipIncome,Research.Bonus,Research.Lance})
                Assert(link.PurchaseAt(upgrade,pos),"purchase "+upgrade);
            Call("UpdateBalance");UI("03ready");Call("CloseTerminal");Zoom(0);
            var exp=Get<Expedition>("run");exp.enabled=true;exp.SelectTool(FieldTool.Lance);
            Board();
            var sites=link.Sites;Debug.Log("QA sites "+string.Join(",",Enumerable.Range(0,sites.Count).Select(i=>sites.Tile(i))));
            var pick=Get<RectTransform>("destinations").Find(sites.Name(1)).GetComponent<Button>();
            pick.onClick.Invoke();Call("UpdateBoarding");Assert(link.LandingIndex==1,"selected");
            UI("04choose");
            var chart=Get<RectTransform>("boarding").GetComponentInChildren<LandingChart>();
            var mesh=chart.canvasRenderer.GetMesh();Assert(mesh.vertexCount>500,"terrain map");
            Debug.Log($"QA chart active={chart.isActiveAndEnabled}, vertices={mesh.vertexCount}, tiles={exp.Surface.Tiles.Count}");
            UI("05narrow",1280,960);
            var save=WorldSave.Load(out bool backup);
            Assert(!backup && save!=null && save.Lab.Destination==1,"disk route");
            link.Go(Stage.Planet);launch=Time.unscaledTime;
          }
          if(step>23){
             var ex=Expedition.Current;
             var link=ex.Link;
             if(Time.unscaledTime-launch>110 || step>10000) throw new Exception("Timeout "+link.Target+" "+link.Running);
             if(link.Target==Stage.Planet && link.Running && !ex.InFlight) {
                if(joinStep++<5)return;
                var ss=Object.FindFirstObjectByType<SurfaceSession>();
                var p=Object.FindFirstObjectByType<Planet>();
                if(!landed){
                    Assert(Vector3.Distance(p.Landing,ss.Feet.normalized)<.001f && p.LandingIndex==1,"new spawn");
                    Assert(ss.NearPad && ss.Gathered()==1,"crew ready");
                    Snap(ss,"06shore");
                    Measure(ss,p);
                    var pose=(SurfacePose)typeof(SurfaceSession).GetField("pose",NonPub).GetValue(ss);
                    var net=(SurfaceNetwork)typeof(SurfaceSession).GetField("net",NonPub).GetValue(ss);
                    var dir=Vector3.ProjectOnPlane(pose.look,pose.up).normalized;
                    pose.firing=true;pose.look=Quaternion.AngleAxis(58,Vector3.Cross(pose.up,dir))*dir;
                    for(int i=0;i<12;i++)net.Step(pose,.05f);
                    double removed=p.Ice.Volume.Removed;
                    Assert(removed>0,"ice carved");
                    earned=link.Stats.ExpectedScience(link.Lab); Assert(earned>5,"forecast");
                    Assert(link.PlotCourse(2),"plot");Snap(ss,"07route");
                    before=link.Remaining;
                    Assert(link.Transfer(ss.Gathered()),"hop");landed=true;joinStep=0;
                    Debug.Log($"QA transfer forecast={earned} removed={removed:F3} gathered={ss.Gathered()}");
                }else if(!came && !went){
                    Assert(link.Transferred && link.LandingIndex==2 && p.LandingIndex==2 && Vector3.Distance(p.Landing,ss.Feet.normalized)<.001f && ss.NearPad,"relocation");
                    Assert(link.Shift==1 && before-link.Remaining>1.95f && !link.PlotCourse(0),"timer");
                    Assert(earned==link.Stats.ExpectedScience(link.Lab),"same work");
                    Debug.Log($"QA arrived site={p.LandingIndex} elapsed={before-link.Remaining:F3}");
                    Snap(ss,"08plateau");typeof(ExpeditionLink).GetField("deadline",NonPub).SetValue(link,-1d);
                }else if(came) {
                    Assert(!link.Transferred && p.LandingIndex==2 && ss.NearPad && link.Shift==2 && link.CanPlot,"new shift");
                    Debug.Log("QA PASS saved route on next landing");Finish(0);
                }
             }
             if(link.Target==Stage.End && !went){
                if(++endFrames<5)return;
                var ss=Object.FindFirstObjectByType<SurfaceSession>();
                Snap(ss,"09income");
                var save=WorldSave.Load(out bool backup);
                Assert(!backup && save!=null && save.Lab.Destination==2 && save.Ice!=null && save.Globe.SequenceEqual(link.GlobeMap),"disk save");
                Assert(link.Lab.BaseReward+link.Lab.BonusReward==earned && link.Lab.ShipReward==5,"exact forecast");
                Debug.Log("QA payout "+earned+" disk "+save.Ice.Length+" bytes");
                went=true;link.ReturnToHub();back=Time.unscaledTime;
             }
             if(link.Target==Stage.Hub && went && !ex.InFlight && !came && Time.unscaledTime>back+1){
                Assert(link.SetAboard(true,StationView.Hatch),"reboard");
                came=true; joinStep=0;link.Go(Stage.Planet);
             }
          }
        }catch(Exception e){Debug.LogError("QA FAIL "+e); Finish(1);}
    }
    // One fresh immutable terrain fixture, independent transport, visits,
    // ice queues and poses per player. No local Steam account is needed.
    static void CheckCrew(Planet p,int count)
    {
        double time=1;
        var wire=new ClubTests.Wire{LocalPeerId=1};
        var links=new ExpeditionLink[count];
        var nets=new SurfaceNetwork[count];
        var feet=new Vector3[count];
        int original=p.LandingIndex;
        try {
            for(int j=0;j<count;j++) {
                var id=(ulong)(j+1);
                var port=j==0 ? wire : new ClubTests.Wire{LocalPeerId=id,Other=wire};
                if(j>0)wire.Guests.Add(id,port);
                links[j]=new ExpeditionLink(port,()=>time);
                nets[j]=new SurfaceNetwork(p,links[j]);
                int index=j;
                nets[j].Land+=at=>feet[index]=at;
            }
            var h=links[0];h.Tick();ClubTests.Fund(h.Lab,1200);h.Arrive();
            var desk=StationView.Terminal+StationView.TerminalAngle*Vector3.back;
            foreach(var key in new[]{Research.Navigation,Research.Navigation,Research.Transfer})
                Assert(h.PurchaseAt(key,desk),"flight licence");
            SurfacePose Pose(int site,int slot) {
                var n=h.Sites.Normal(site); var look=h.Sites.Look(site);
                var up=LandingSites.Slot(n,look,slot,p.Radius);
                return new SurfacePose{up=up,height=p.Ice.Ground(up),look=Vector3.ProjectOnPlane(look,up).normalized};
            }
            void Depart(int dest) {
                time++;h.Tick();
                for(int j=1;j<count;j++) { links[j].Arrive();links[j].Tick(); }
                foreach(var n in nets)n.ResetPlayers();
                // Baseline in hub. Neither surface trip gets another Snapshot header.
                nets[0].Step(default,0);
                for(int j=1;j<count;j++)nets[j].Step(default,0);
                foreach(var peer in links)Assert(peer.SetAboard(true,StationView.Hatch),"crew aboard");
                for(int j=1;j<count;j++)links[j].Tick();
                Assert(h.CanLaunch && h.SelectLanding(dest),"plan");
                h.Go(Stage.Planet);h.Arrive();h.Tick();
                for(int j=1;j<count;j++){links[j].Arrive();links[j].Tick();feet[j]=Vector3.zero;}
                foreach(var n in nets)n.ResetPlayers();
                p.LandingIndex=dest;
                nets[0].Step(Pose(dest,0),0);
                for(int j=1;j<count;j++){
                    for(int k=0;k<20&&!nets[j].Ready;k++)nets[j].Step(default,0);
                    Assert(nets[j].Ready && (feet[j]-p.Landing).sqrMagnitude<1e-7f,"returning guest #"+j+" site "+dest);
                }
                foreach(var peer in links)peer.ConfirmLanding();
                for(int j=1;j<count;j++)links[j].Tick();
                h.Tick();Assert(links.All(peer=>peer.Running),"start all");
            }
            Depart(0);time+=31;h.Tick();
            h.Go(Stage.Hub);h.Arrive();Depart(1);
            void Report(int site,uint seq) {
                for(int j=1;j<count;j++){
                    using var stream=new MemoryStream();
                    SurfaceNetwork.WritePoses(new BinaryWriter(stream),seq,(ulong)j+1,Pose(site,j),null);
                    links[j].Send(stream.ToArray(),false);
                    Assert(nets[0].Others.TryGetValue((ulong)j+1,out var remote) &&
                        Vector3.Distance(remote.up,Pose(site,j).up)<.0001f,"verified pose "+j);
                }
            }
            Report(1,1);var stale=wire.Guests[2].LastPacket;
            Assert(h.PlotCourse(2)&&!h.Transfer(count-1)&&h.Transfer(count),"entire crew required");
            h.Tick();p.LandingIndex=2;
            foreach(var n in nets)n.Relocate();
            wire.Guests[2].Send(stale,false);
            Assert(nets[0].Others.Count==0,"old poses filtered");
            for(int j=1;j<count;j++){
                for(int k=0;k<20 && nets[j].Relocating;k++)nets[j].Step(Pose(2,j),0);
                Assert(!nets[j].Relocating && (feet[j]-p.Landing).sqrMagnitude<1e-7f,"resample guest "+j);
            }
            Report(2,4);
            Debug.Log($"QA PASS {count} links + surface networks, lobby sync, base, second shift at lake, plateau transfer, stale pose, movement");
        } finally {
            p.LandingIndex=original;
            foreach(var n in nets)n?.Dispose();
            foreach(var peer in links)peer?.Dispose();
        }
    }
    static int earned,endFrames;
    static float before;
    static void Snap(SurfaceSession s,string id){
        var hud=(LittlePlanet.UI.EclipseHud)typeof(SurfaceSession).GetField("hud",NonPub).GetValue(s);
        var root=(RectTransform)hud.transform;var c=root.GetComponent<Canvas>();cam=s.View;
        c.renderMode=RenderMode.WorldSpace;c.worldCamera=cam;
        root.sizeDelta=new Vector2(1920,1080);Canvas.ForceUpdateCanvases();
        typeof(LittlePlanet.UI.EclipseHud).GetField("nextRefresh",NonPub).SetValue(hud,-1f);
        typeof(LittlePlanet.UI.EclipseHud).GetMethod("LateUpdate",NonPub).Invoke(hud,null);
        const float d=.06f;
        root.SetPositionAndRotation(cam.transform.position+cam.transform.forward*d,cam.transform.rotation);
        root.localScale=Vector3.one*(2*d*Mathf.Tan(.5f*cam.fieldOfView*Mathf.Deg2Rad)/1080);
        Draw(cam,id,1600,900,()=>{Canvas.ForceUpdateCanvases();});
        c.renderMode=RenderMode.ScreenSpaceOverlay;
    }
    static void Measure(SurfaceSession ss,Planet p) {
        var sites=ss.GetComponent<Planet>().Sites;
        var aim=p.Tiles[2154].Center.normalized;
        var land=typeof(SurfaceSession).GetMethod("Land",NonPub);
        var heading=typeof(SurfaceSession).GetField("heading",NonPub);
        var marks=(SurfaceLandmarks)typeof(SurfaceSession).GetField("landmarks",NonPub).GetValue(ss);
        for(int i=0;i<sites.BaseCount;i++){
           marks.MoveTo(i);var start=sites.Normal(i);
           for(int slot=0;slot<8;slot++){
              var at=LandingSites.Slot(start,sites.Look(i),slot,p.Radius);
              Assert(p.Ice.InBelt(at) && p.Ice.CanStand(at,p.Ice.Ground(at)),"can stand "+i+" slot "+slot);
              land.Invoke(ss,new object[]{at});
              Assert(ss.NearPad,"slot near pad "+i+" "+slot);
              if(i>1)continue;
              heading.SetValue(ss,Vector3.ProjectOnPlane(aim,at).normalized);
              int k=0;
              for(;k<900 && Vector3.Distance(aim,ss.Feet.normalized)*p.Radius>1;k++)ss.Walk(Vector2.up,Vector2.zero,1f/30,false,true);
              Assert(k<900,"shore reached");
              Debug.Log($"QA SITE {i} slot {slot} shore {k/30f:F2}");
           }
        }
        marks.MoveTo(1);land.Invoke(ss,new object[]{sites.Normal(1)});
    }
    const BindingFlags NonPub=BindingFlags.NonPublic|BindingFlags.Instance;
    static void Assert(bool ok,string label){if(!ok)throw new Exception(label);}
    static void SetLab(int balance,float melt) {
       var lab=Get<ExpeditionLink>("link").Lab;
       typeof(CrewResearch).GetProperty("Science",NonPub).SetValue(lab,balance);
       lab.RestoreVolume(melt); Call("UpdateBalance");
    }
    static void Zoom(float f){Set("zoom",f); typeof(StationScene).GetMethod("TerminalUpdate",NonPub).Invoke(scene,new object[]{null});}
    static Camera cam;static StationView view;
    static void Draw(Camera cam,string id,int w,int h,Action prepare=null) {
        Directory.CreateDirectory("Final");id="Final/"+id;
        var rt=RenderTexture.GetTemporary(w,h,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Default,4);
        var prev=cam.targetTexture;
        cam.targetTexture=rt;cam.aspect=(float)w/h;
        prepare?.Invoke();cam.Render();
        var srgb=RenderTexture.GetTemporary(w,h,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
        Graphics.Blit(rt,srgb);RenderTexture.active=srgb;
        var t=new Texture2D(w,h,TextureFormat.RGB24,false);
        t.ReadPixels(new Rect(0,0,w,h),0,0);t.Apply();
        File.WriteAllBytes(id+".png",t.EncodeToPNG());
        cam.targetTexture=prev;cam.ResetAspect(); RenderTexture.active=null;
        RenderTexture.ReleaseTemporary(srgb);
        RenderTexture.ReleaseTemporary(rt);Object.Destroy(t);
    }
    static void UI(string id,int w=1600,int h=900) {
        var cam=Get<StationView>("view").Camera;
        var root=Get<RectTransform>("canvas");var c=root.GetComponent<Canvas>();
        cam.aspect=(float)w/h;
        c.renderMode=RenderMode.WorldSpace;c.worldCamera=cam;
        root.sizeDelta=new Vector2(w,h);
        if(Get<RectTransform>("page")!=null)Get<RectTransform>("page").localScale=Vector3.one*Mathf.Min(1,Mathf.Min(h/870f,w/1540f));
        const float d=.91f;
        root.SetPositionAndRotation(cam.transform.position+cam.transform.forward*d,cam.transform.rotation);
        root.localScale=Vector3.one*(2*d*Mathf.Tan(.5f*cam.fieldOfView*Mathf.Deg2Rad)/h);
        Draw(cam,id,w,h,()=>{Canvas.ForceUpdateCanvases();});
        c.renderMode=RenderMode.ScreenSpaceOverlay;
    }
}
#endif
