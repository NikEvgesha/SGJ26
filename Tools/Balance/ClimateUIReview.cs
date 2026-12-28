#if UNITY_EDITOR
// Copy into Assets (outside Editor) only in an isolated test project.
// -batchmode -force-d3d11 -executeMethod ClimateUIReview.Run, without -quit.
// Purchasing milestones are staged UI fixtures, never campaign measurements.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using LittlePlanet.PlanetSystem;
using LittlePlanet.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;
using Stage=LittlePlanet.PlanetSystem.Stage;

public static class ClimateUIReview
{
    const string Key="ClimateUIReview.active";
    const BindingFlags Private=BindingFlags.NonPublic|BindingFlags.Instance;
    static StationScene scene;
    static int frame;
    static T Get<T>(string field)=>(T)typeof(StationScene).GetField(field,Private).GetValue(scene);
    static void Set(string field,object value)=>typeof(StationScene).GetField(field,Private).SetValue(scene,value);
    static void Call(string method,params object[] args)=>typeof(StationScene).GetMethod(method,Private).Invoke(scene,args);
    static void Check(bool value,string why) {if(!value)throw new Exception(why);}

    public static void Run()
    {
        Check(Application.isBatchMode && !WorldSave.Preview && !PlanetLayout.Active.IsTrial,"isolated regular map only");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        EditorSceneManager.playModeStartScene=null;
        SessionState.SetBool(Key,true);
        EditorApplication.EnterPlaymode();
    }
    [InitializeOnLoadMethod] static void Watch()=>EditorApplication.update+=Step;
    static void Step()
    {
        if (!SessionState.GetBool(Key,false) || !EditorApplication.isPlaying || !Application.isPlaying) return;
        try
        {
            if (++frame==7)
            {
                WorldSave.Folder=Path.GetFullPath("ClimateUI/Worlds");
                Directory.CreateDirectory(WorldSave.Folder);
                var run=Expedition.Open();
                run.enabled=false;
                run.Link.Go(Stage.Hub);
                UnityEngine.SceneManagement.SceneManager.LoadScene("SampleScene");
            }
            if(frame!=23)return;
            scene=Object.FindFirstObjectByType<StationScene>();
            Inspect();
            Debug.Log("QA PASS climate UI, research, polar preview, final board, shift totals and victory");
            SessionState.SetBool(Key,false);
            EditorApplication.Exit(0);
        }
        catch(Exception e)
        {
            Debug.LogError("QA FAIL "+e);
            SessionState.SetBool(Key,false);
            EditorApplication.Exit(1);
        }
    }

    static void Inspect()
    {
        var link=Get<ExpeditionLink>("link");
        var desk=StationView.Terminal+StationView.TerminalAngle*Vector3.back;
        var lab=link.Lab;
        var globe=Get<StationView>("view").Globe;
        var orientation=globe.rotation;
        void Buy(Research item)=>Check(link.PurchaseAt(item,desk),"could not buy "+item);
        void Click(string caption)
        {
            var button=Get<RectTransform>("offers").Find(caption).GetComponent<Button>();
            Check(button!=null && button.interactable,"disabled "+caption);
            button.onClick.Invoke();
        }
        Set("deckEye",desk);
        Set("shopTab",1);
        Call("OpenTerminal");
        Set("zoom",1f);
        Call("TerminalUpdate",new object[]{null});
        Click("Климат");
        Check(!link.CanPurchase(Research.ThermalFleet),"locked at start");
        Snapshot("01-frozen");
        Click(">");
        Check(link.LandingIndex==0 && Get<int>("climateSite")==1,"browsing changed destination");
        Check(Quaternion.Angle(globe.rotation,orientation)<.1f,"station globe moved");
        var shot=Get<RenderTexture>("climateView");
        Check(shot!=null && shot.IsCreated(),"missing preview");
        ClubTests.Fund(lab,40000);
        lab.RestoreVolume(42000);
        link.Progress=new PlanetProgress(.099f,25,36000,.048f);
        foreach(var item in new[]{Research.Lance,Research.Water,Research.Duo,Research.Scanner,
            Research.Navigation,Research.Navigation,Research.Navigation,Research.Transfer})
            Buy(item);
        Call("UpdateBalance");
        Click("Купить    "+lab.Price(Research.ThermalFleet));
        Check(lab.Level(Research.ThermalFleet)==1,"heat level");
        Click("Купить    "+lab.Price(Research.SeederFleet));
        Click("Купить    "+lab.Price(Research.Climate));
        Check(!link.CanPurchase(Research.Poles),"should require enough ice and soil");
        Snapshot("02-drones",1280,960);
        link.Progress=new PlanetProgress(.10f,28,38000,.05f,582,972,124);
        Call("UpdateBalance");
        for(int i=0;i<3;i++)Click(">");
        Snapshot("03-north");
        int balance=lab.Science;
        Click("Открыть");
        Check(link.OpenSites==6 && lab.Science==balance,"both poles, no charge");
        Click(">");
        Snapshot("04-south",1280,720);
        Click("Корабль");
        Check(!shot.IsCreated(),"released climate texture");
        Click("Климат");
        Check(link.LandingIndex==0 && Get<int>("climateSite")==0,"fresh preview on re-entry");
        Call("CloseTerminal");
        Set("zoom",0f);
        Call("TerminalUpdate",new object[]{null});
        Buy(Research.Bonus);
        Buy(Research.ShipIncome);
        Results("06-team",ClimatePlan.ManualIce-1,ClimatePlan.ManualGrowth-1,false);
        Results("07-ice",ClimatePlan.ManualIce,0,true);
        link.Progress=new PlanetProgress(1,100,747335,1,862,1935,204);
        Call("ShowProgress",link.Progress);
        Check(Get<TMP_Text>("greenValue").text=="100 %" && Get<int>("shopTab")==3,"completion");
        Check(StationScene.ClimatePercent(.9999999f)!="100 %","rounded before completion");
        Check(StationScene.ClimatePercent(.099999f)=="9,99 %" &&
            StationScene.ClimatePercent(.049999f)=="4,99 %" &&
            StationScene.ClimatePercent(.10f)=="10 %" && StationScene.ClimatePercent(.05f)=="5 %",
            "polar threshold shown early or late");
        var board=Get<TMP_Text>("objective").transform.parent;
        var cam=Get<StationView>("view").Camera;
        cam.transform.SetPositionAndRotation(board.position-board.forward*3.7f,board.rotation);
        cam.fieldOfView=50;
        var header=Get<RectTransform>("deckHeader");
        header.gameObject.SetActive(false);
        Get<RectTransform>("footHud").gameObject.SetActive(false);
        Capture(cam,"05-complete",1600,900);
        ValidateLabels(board);
        Results("08-victory",0,ClimatePlan.ManualGrowth,true);
    }

    // Use the live settlement widget from the inactive surface scene with
    // staged player shares, without asking Steam for any player identities.
    static void Results(string id,int melted,int growth,bool active)
    {
        var run=Get<Expedition>("run");
        var link=run.Link;
        var lab=link.Lab;
        var stats=link.Stats;
        int crew=run.Steam.IsAvailable ? 1 : 4;
        stats.Rows.Clear();
        for (int i=0;i<crew;i++)
        {
            stats.Credit((ulong)i,(double)melted/crew);
            stats.CreditGrowth((ulong)i,(double)growth/crew);
        }
        int before=lab.Science, auto=link.Progress.AutoScience;
        lab.Settle(melted,growth,lab.TotalMelted+melted);
        stats.Settle(lab.BaseReward+lab.BonusReward,lab);
        lab.ApplyFleet(lab.TotalMelted+link.Progress.AutoIce,auto);
        Check(ClimatePlan.Active(link)==active,"manual boost "+id);
        int earned=stats.Rows.Sum(row=>row.Earned)+auto;
        Check(earned==lab.Science-before && earned==lab.ExpectedScience(melted,growth)+auto,"payout sum "+id);
        var cam=Get<StationView>("view").Camera;
        var panel=new GameObject("Settlement",typeof(RectTransform),typeof(Canvas),typeof(Image));
        var rect=(RectTransform)panel.transform;
        var canvas=panel.GetComponent<Canvas>();
        canvas.renderMode=RenderMode.WorldSpace;
        canvas.worldCamera=cam;
        rect.sizeDelta=new Vector2(1920,1080);
        const float distance=.12f;
        rect.SetPositionAndRotation(cam.transform.position+cam.transform.forward*distance,cam.transform.rotation);
        rect.localScale=Vector3.one*(2*distance*Mathf.Tan(.5f*cam.fieldOfView*Mathf.Deg2Rad)/1080);
        panel.GetComponent<Image>().color=EclipseHud.ResultsBackdrop;
        var hud=Object.FindFirstObjectByType<EclipseHud>(FindObjectsInactive.Include);
        void Field(string key,object value)=>typeof(EclipseHud).GetField(key,Private).SetValue(hud,value);
        Field("run",run);
        Field("surface",run.Surface.GetComponent<SurfaceSession>());
        Field("endScreen",panel);
        typeof(EclipseHud).GetMethod("MakeResults",Private).Invoke(hud,null);
        Capture(cam,id,1600,900);
        ValidateLabels(rect);
        var labels=panel.GetComponentsInChildren<TMP_Text>();
        bool Has(string title)=>labels.Any(l=>l.text==title);
        void Amount(string name,string amount)
        {
            var label=labels.Single(l=>l.text==name);
            Check(labels.Any(l=>l.text==amount && l.rectTransform.anchoredPosition.x>250 &&
                Mathf.Abs(l.rectTransform.anchoredPosition.y-label.rectTransform.anchoredPosition.y)<1),name+" "+id);
        }
        Amount(active ? $"Дроны   ·   +{ClimatePlan.ManualBoost} % мощности" : "Дроны","+"+auto);
        Amount("Общий доход","+"+earned);
        Amount("Общий баланс",lab.Science.ToString());
        Check(Has(link.Progress.Complete ? "Планета восстановлена!" : "Конец смены"),"result title "+id);
        panel.SetActive(false);
        Object.Destroy(panel);
    }

    static void ValidateLabels(Transform panel)
    {
        foreach(var label in panel.GetComponentsInChildren<TMP_Text>())
        {
            if (!label.isActiveAndEnabled || string.IsNullOrEmpty(label.text)) continue;
            label.ForceMeshUpdate();
            Check(!label.isTextTruncated,"clipped label "+label.text);
        }
    }
    static void Snapshot(string id,int width=1600,int height=900)
    {
        var cam=Get<StationView>("view").Camera;
        var root=Get<RectTransform>("canvas");
        var canvas=root.GetComponent<Canvas>();
        canvas.renderMode=RenderMode.WorldSpace;
        canvas.worldCamera=cam;
        root.sizeDelta=new Vector2(width,height);
        var page=Get<RectTransform>("page");
        page.localScale=Vector3.one*Mathf.Min(1,Mathf.Min(height/870f,width/1540f));
        const float distance=.91f;
        root.SetPositionAndRotation(cam.transform.position+cam.transform.forward*distance,cam.transform.rotation);
        root.localScale=Vector3.one*(2*distance*Mathf.Tan(.5f*cam.fieldOfView*Mathf.Deg2Rad)/height);
        Capture(cam,id,width,height);
        ValidateLabels(page);
        canvas.renderMode=RenderMode.ScreenSpaceOverlay;
    }
    static void Capture(Camera cam,string id,int width,int height)
    {
        var rt=RenderTexture.GetTemporary(width,height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Default,4);
        var rgb=RenderTexture.GetTemporary(width,height,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
        var pixels=new Texture2D(width,height,TextureFormat.RGB24,false);
        var previous=RenderTexture.active;
        try
        {
            cam.targetTexture=rt;
            cam.aspect=(float)width/height;
            Canvas.ForceUpdateCanvases();
            cam.Render();
            Graphics.Blit(rt,rgb);
            RenderTexture.active=rgb;
            pixels.ReadPixels(new Rect(0,0,width,height),0,0);
            pixels.Apply();
            File.WriteAllBytes("ClimateUI/"+id+".png",pixels.EncodeToPNG());
        }
        finally
        {
            cam.targetTexture=null;
            cam.ResetAspect();
            RenderTexture.active=previous;
            RenderTexture.ReleaseTemporary(rt);
            RenderTexture.ReleaseTemporary(rgb);
            Object.Destroy(pixels);
        }
    }
}
#endif
