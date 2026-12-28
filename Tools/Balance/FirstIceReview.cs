#if UNITY_EDITOR
// Copy into Assets (outside Editor) of a disposable project copy.
// -batchmode -force-d3d11 -executeMethod FirstIceReview.Run (without -quit).
// Captures are written to FirstIce/ in that copy. No user checkpoint is loaded.
using System;
using System.IO;
using System.Reflection;
using LittlePlanet.PlanetSystem;
using LittlePlanet.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Stage=LittlePlanet.PlanetSystem.Stage;

public static class FirstIceReview
{
    const BindingFlags Private=BindingFlags.NonPublic|BindingFlags.Instance;
    const string Key="LittlePlanet.FirstIceReview";
    static int step,settle;
    static float started;
    static bool launched;
    static T Get<T>(object instance,string field) =>
        (T)instance.GetType().GetField(field,Private).GetValue(instance);
    static void Check(bool ok,string label)
    {
        if (!ok) throw new InvalidOperationException(label);
    }

    public static void Run()
    {
        Check(Application.isBatchMode && !WorldSave.Preview && !PlanetLayout.Active.IsTrial,
            "Use a disposable copy of the default world in batch mode.");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        EditorSceneManager.playModeStartScene=null;
        SessionState.SetBool(Key,true);
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod] static void Watch() => EditorApplication.update+=Frame;

    static void Finish(int status)
    {
        SessionState.SetBool(Key,false);
        EditorApplication.Exit(status);
    }

    static void Frame()
    {
        if (!SessionState.GetBool(Key,false) || !EditorApplication.isPlaying || !Application.isPlaying) return;
        try
        {
            if (++step==7)
            {
                WorldSave.Folder=Path.GetFullPath("QAWorlds/FirstIce");
                FirstIceGuideTests.Run();
                var run=Expedition.Open();
                run.enabled=false;
                typeof(SuitStyle).GetField("active",BindingFlags.Static|BindingFlags.NonPublic)
                    .SetValue(null,new SuitStyle.Profile("Temporary.QA."+Guid.NewGuid()+".",0,false));
                run.Link.Go(Stage.Hub);
                UnityEngine.SceneManagement.SceneManager.LoadScene("SampleScene");
                started=Time.unscaledTime;
            }
            if (step<22) return;
            var ex=Expedition.Current;
            var link=ex.Link;
            Check(step<10000 && Time.unscaledTime-started<120,"First flight timed out: "+link.Target);
            if (!launched)
            {
                if (ex.Surface==null || !link.SetAboard(true,StationView.Hatch)) return;
                Check(link.CanLaunch && link.Shift==0 && link.LandingIndex==0,"new base flight");
                ex.ThirdPerson=false;
                ex.enabled=true;
                link.Go(Stage.Planet);
                launched=true;
                return;
            }
            Check(link.Target==Stage.Planet,"missed surface");
            if (!link.Running || ex.InFlight || ++settle<3) return;
            var session=ex.Surface.GetComponent<SurfaceSession>();
            if (!session.Ready || session.Restoring || session.InFlight) return;
            Check(link.Shift==1 && session.ActiveTool==FieldTool.Burner,"starter burner");
            Physics.SyncTransforms();
            FirstIceGuideTests.CheckSurface(ex.Surface);
            Capture(ex,session);
            Debug.Log("QA PASS first ice");
            Finish(0);
        }
        catch (Exception e)
        {
            Debug.LogError("QA FAIL first ice "+e);
            Finish(1);
        }
    }

    static void Capture(Expedition ex,SurfaceSession s)
    {
        var planet=ex.Surface;
        var guide=s.FirstIce;
        var pose=Get<SurfacePose>(s,"pose");
        var heading=Get<Vector3>(s,"heading");
        var reach=ex.Link.Lab.Value(Research.BurnerReach);
        Check(guide.Active && planet.Ice.Volume.Removed==0,"clean first shift");
        // Batch editors without a focused input device intentionally pause the
        // cue. Inject only the playing flag into that local presentation step.
        if (!Application.isFocused)
        {
            guide.Tick(planet.Ice,pose.Eye,pose.up,heading,reach,1/30f,true);
            Debug.Log("QA first ice: simulated focus for batch editor");
        }
        Check(guide.Visible && guide.Turn>0 && guide.Turn<45,"initial marker");
        var point=guide.Point;
        Debug.Log($"QA first ice: turn {guide.Turn:F1}°, range {Vector3.Distance(point,pose.Eye):F2} m");
        Snap(s,"01-fps",true);
        Snap(s,"02-narrow",true,1280,960);

        // Use the real shoulder camera and the unmodified burner contact.
        var player=Get<PlayerView>(s,"playerView");
        var torch=Get<SurfaceGear>(s,"torch");
        planet.Ice.Aim(pose.Eye,pose.look,out var contact,out _,reach);
        var target=planet.transform.TransformPoint(contact);
        Check(player.Place(true,pose.Eye,pose,target),"third person camera obstructed");
        torch.Visible(false);
        Snap(s,"03-shoulder",true);

        // View the same mark after a turn, without writing a new heading to
        // the live controller. The marker must stay at the original contact.
        var turned=pose;
        turned.look=Quaternion.AngleAxis(135,pose.up)*pose.look;
        planet.Ice.Aim(turned.Eye,turned.look,out contact,out _,reach);
        target=planet.transform.TransformPoint(contact);
        player.Place(false,pose.Eye,turned,target);
        torch.Visible(true);
        torch.Hand(0,false,false,target);
        guide.Tick(planet.Ice,pose.Eye,pose.up,Quaternion.AngleAxis(135,pose.up)*heading,reach,1/30f,true);
        Check(guide.Point==point && guide.Turn< -95,"behind camera");
        Snap(s,"04-turn",true);

        // A real host heat application credits the local identity. Let the
        // session consume that credit and dismiss the cue without a fake click.
        var net=Get<SurfaceNetwork>(s,"net");
        pose.look=(point-pose.Eye).normalized;
        pose.firing=true;
        for (int i=0;i<12;i++) net.Step(pose,.05f);
        double credit=ex.Link.Stats.Melted(ex.Link.LocalPeerId);
        Check(credit>0 && planet.Ice.Volume.Removed>0,"starter did not melt ice at marker");
        typeof(SurfaceSession).GetMethod("LateUpdate",Private).Invoke(s,null);
        Check(!guide.Active && !guide.Visible && Get<Vector3>(s,"heading")==heading,"dismiss or heading");
        Snap(s,"05-melted",false);
        Debug.Log($"QA first ice: credited {credit:F3} m3");
    }

    static void Snap(SurfaceSession session,string id,bool visible,int width=1600,int height=900)
    {
        var hud=Get<EclipseHud>(session,"hud");
        var root=(RectTransform)hud.transform;
        var canvas=root.GetComponent<Canvas>();
        var cam=session.View;
        var target=RenderTexture.GetTemporary(width,height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Default,4);
        var srgb=RenderTexture.GetTemporary(width,height,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
        var previous=cam.targetTexture;
        var active=RenderTexture.active;
        var mode=canvas.renderMode;
        var frame=new Texture2D(width,height,TextureFormat.RGB24,false);
        try
        {
            cam.targetTexture=target;
            cam.aspect=(float)width/height;
            canvas.renderMode=RenderMode.WorldSpace;
            canvas.worldCamera=cam;
            root.sizeDelta=new Vector2(width,height);
            Canvas.ForceUpdateCanvases();
            typeof(EclipseHud).GetField("nextRefresh",Private).SetValue(hud,-1f);
            typeof(EclipseHud).GetMethod("LateUpdate",Private).Invoke(hud,null);
            var pin=Get<RectTransform>(hud,"firstIcePin");
            Check((pin!=null && pin.gameObject.activeInHierarchy)==visible,"pin state "+id);
            const float d=.06f;
            root.SetPositionAndRotation(cam.transform.position+cam.transform.forward*d,cam.transform.rotation);
            root.localScale=Vector3.one*(2*d*Mathf.Tan(.5f*cam.fieldOfView*Mathf.Deg2Rad)/height);
            Canvas.ForceUpdateCanvases();
            cam.Render();
            Graphics.Blit(target,srgb);
            RenderTexture.active=srgb;
            frame.ReadPixels(new Rect(0,0,width,height),0,0);
            frame.Apply();
            Directory.CreateDirectory("FirstIce");
            File.WriteAllBytes("FirstIce/"+id+".png",frame.EncodeToPNG());
        }
        finally
        {
            cam.targetTexture=previous;
            cam.ResetAspect();
            canvas.renderMode=mode;
            RenderTexture.active=active;
            RenderTexture.ReleaseTemporary(srgb);
            RenderTexture.ReleaseTemporary(target);
            UnityEngine.Object.Destroy(frame);
        }
    }
}
#endif
