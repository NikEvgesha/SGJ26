#if UNITY_EDITOR
// Copy into Assets (outside Editor) of a disposable project copy.
// -batchmode -force-d3d11 -executeMethod BiomeReview.Run (without -quit).
// Captures are written to Biomes/ in that copy. No user checkpoint is loaded.
using System;
using System.IO;
using System.Reflection;
using LittlePlanet.PlanetSystem;
using LittlePlanet.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Stage=LittlePlanet.PlanetSystem.Stage;

public static class BiomeReview
{
    const BindingFlags Private=BindingFlags.NonPublic|BindingFlags.Instance;
    const string Key="LittlePlanet.BiomeReview";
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
                WorldSave.Folder=Path.GetFullPath("QAWorlds/Biomes");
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
            Capture(ex,session);
            Debug.Log("QA PASS biomes");
            Finish(0);
        }
        catch (Exception e)
        {
            Debug.LogError("QA FAIL biomes "+e);
            Finish(1);
        }
    }

    static void Capture(Expedition run,SurfaceSession session)
    {
        var p=run.Surface;
        var v=p.Ice.Volume;
        var sites=p.Sites;
        var cam=session.View;
        Check(sites.Count==6 && v.Removed==0,"expected fresh six-site world");
        Directory.CreateDirectory("Biomes");

        // Keep the game's own terrain, ocean, foliage, camera, lighting and shuttle.
        // Only accelerate restoration. No inventory, saved world or render changes.
        v.Removed=424092.126;
        p.SetEquatorMelt(1);
        for(int id=0;id<p.Tiles.Count;id++)
            v.RestoreBiome(id,2);
        v.Flush();
        p.FlushBiomes();
        p.SetEquatorMelt(1);
        Check(Mathf.Abs(p.CurrentWaterRadius-p.HighWater)<.001f,"sea at high water");
        Physics.SyncTransforms();

        var marks=Get<SurfaceLandmarks>(session,"landmarks");
        Get<SurfaceGear>(session,"torch").Visible(false);
        Get<PlayerView>(session,"playerView").Hide();
        var hud=Get<EclipseHud>(session,"hud");
        hud.gameObject.SetActive(false);
        p.SetAtmosphere(100);
        var sky=cam.GetComponent<Skybox>().material;
        var garden=Get<SurfaceGarden>(p,"_surfaceGarden");
        var bed=p.GetComponent<MeshFilter>().sharedMesh;
        var mask=bed.uv3;
        Check(mask.Length==bed.vertexCount && Array.Exists(mask,q=>q.x==1),"restored terrain mask");
        string[] ids={"steppe","tropics","desert","woodland","tundra","polar-garden"};
        SurfaceBiome.Kind[] expected={SurfaceBiome.Kind.Steppe,SurfaceBiome.Kind.Tropics,
            SurfaceBiome.Kind.Desert,SurfaceBiome.Kind.Woodland,SurfaceBiome.Kind.Tundra,SurfaceBiome.Kind.PolarGarden};

        for(int site=0;site<sites.Count;site++)
        {
            var up=sites.Normal(site);
            var forward=sites.Look(site);
            Check(SurfaceBiome.At(up)==expected[site],"unexpected region at "+site+" "+SurfaceBiome.Name(up));
            marks.MoveTo(site);
            marks.PlaceShuttle(true);
            float bedHeight=p.Ice.Ground(up);
            var point=up*bedHeight;
            Check(!Physics.Raycast(p.transform.TransformPoint(point+up*5),
                -p.transform.TransformDirection(up),5.1f,IceVolume.Mask,QueryTriggerInteraction.Ignore),"ice on pad "+site);
            // Pick a planted direction within a short walk of the usual spawn.
            Aim(point+up*1.12f,forward,up,8,63);
            var mesh=Get<Mesh>(garden,"canopy");
            Check(mesh!=null && mesh.vertexCount>0 && mesh.vertexCount<=65535,"canopy missing "+site);
            var foliage=mesh.vertices;
            foreach(var vertex in foliage) Check(float.IsFinite(vertex.sqrMagnitude),"invalid plant");
            var best=forward;
            float high=float.MinValue;
            for(int turn=-165;turn<=180;turn+=15)
            {
                Vector3 axis=Quaternion.AngleAxis(turn,up)*forward;
                var pad=Vector3.ProjectOnPlane(marks.Pad-point,up);
                if (Vector3.Dot(axis,pad.normalized)>.68f) continue;
                float score=0;
                for(int i=0;i<foliage.Length;i+=4)
                {
                    var rel=foliage[i]-point;
                    float ahead=Vector3.Dot(axis,rel);
                    if(ahead<1 || ahead>14) continue;
                    float side=Vector3.Dot(Vector3.Cross(up,axis),rel);
                    if(Mathf.Abs(side)>.9f*ahead) continue;
                    score+=Mathf.Max(.1f,1-Mathf.Abs(side/ahead))/(2+ahead);
                }
                if(score<=high) continue;
                high=score;
                best=axis;
            }
            string name=(site+1).ToString("00")+"-"+ids[site];
            Aim(point+up*1.12f,best,up,9,61);
            if (site==0)
            {
                Atmosphere(0);
                Snap(cam,name+"-space");
                Atmosphere(50);
                Snap(cam,name+"-half");
                Atmosphere(100);
            }
            Snap(cam,name);
            var far=point+up*5.35f-best*3.5f;
            Aim(far,best,up,22,68);
            Snap(cam,name+"-wide");
            Debug.Log($"QA biome {site} {SurfaceBiome.Name(up)} tile={sites.Tile(site)} vertices={mesh.vertexCount}");
        }
        foreach(string shaderName in new[]{"SurfaceBed","BiomeCanopy","CaveIce","OrbitalGlobe","CondensateGrowth","EclipseSky"})
        {
            var shader=Resources.Load<Shader>(shaderName);
            Check(shader!=null && shader.isSupported && !ShaderUtil.ShaderHasError(shader),"shader "+shaderName);
        }

        void Atmosphere(float air)
        {
            p.SetAtmosphere(air);
            hud.UpdateSurfaceSky();
            Check(Mathf.Abs(sky.GetVector("_Climate").w-air*.01f)<.001f,"atmosphere "+air);
        }

        void Aim(Vector3 eye,Vector3 forward,Vector3 up,float angle,float fov)
        {
            var rot=Quaternion.LookRotation(forward,up)*Quaternion.Euler(angle,0,0);
            cam.transform.SetPositionAndRotation(p.transform.TransformPoint(eye),p.transform.rotation*rot);
            cam.fieldOfView=fov;
            hud.UpdateSurfaceSky();
            Check(Vector3.Dot(sky.GetVector("_Horizon"),p.transform.TransformDirection(eye.normalized))>.999f,
                "radial sky horizon");
            garden.Tick();
        }
    }

    static void Snap(Camera cam,string id)
    {
        const int width=1600,height=900;
        var target=RenderTexture.GetTemporary(width,height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Default,4);
        var srgb=RenderTexture.GetTemporary(width,height,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
        var previous=cam.targetTexture;
        var active=RenderTexture.active;
        var frame=new Texture2D(width,height,TextureFormat.RGB24,false);
        try
        {
            cam.targetTexture=target;
            cam.aspect=(float)width/height;
            cam.Render();
            Graphics.Blit(target,srgb);
            RenderTexture.active=srgb;
            frame.ReadPixels(new Rect(0,0,width,height),0,0);
            frame.Apply();
            File.WriteAllBytes("Biomes/"+id+".png",frame.EncodeToPNG());
        }
        finally
        {
            cam.targetTexture=previous;
            cam.ResetAspect();
            RenderTexture.active=active;
            RenderTexture.ReleaseTemporary(srgb);
            RenderTexture.ReleaseTemporary(target);
            UnityEngine.Object.Destroy(frame);
        }
    }
}
#endif
