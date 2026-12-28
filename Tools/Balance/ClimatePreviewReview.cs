#if UNITY_EDITOR
// In a disposable copy with Climate.world and Garden.world at its root,
// run -executeMethod ClimatePreviewReview.Run -climate-preview or -garden-preview.
using System;
using System.IO;
using System.Reflection;
using LittlePlanet.PlanetSystem;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Stage=LittlePlanet.PlanetSystem.Stage;

public static class ClimatePreviewReview
{
    const string Key="LittlePlanet.ClimatePreviewReview";
    static int phase,frame,site;
    static string dir;
    static void Check(bool result,string message)
    {
        if(!result) throw new InvalidOperationException(message);
    }

    public static void Run()
    {
        Check(Application.isBatchMode && WorldSave.ClimatePreview && !PlanetLayout.Active.IsTrial,"preview only");
        EditorSceneManager.playModeStartScene=AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/Scenes/MainMenu.unity");
        SessionState.SetBool(Key,true);
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod] static void Watch() => EditorApplication.update+=Frame;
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
            if(++frame<12) return;
            Check(frame<10000,"timeout phase "+phase);
            var run=Expedition.Current;
            if(run==null || run.Loading) return;
            var link=run.Link;
            if(phase==0)
            {
                WorldSave.Folder=dir=Path.GetFullPath("QAWorlds/"+Guid.NewGuid());
                Check(!WorldSave.Exists && WorldSave.Load(out _)==null,"preview read a real slot");
                var station=UnityEngine.Object.FindFirstObjectByType<StationScene>();
                typeof(StationScene).GetMethod("Play",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(station,null);
                Check(link.Target==Stage.Hub,"menu failed to load the example");
                phase++;
                return;
            }
            if(!run.Surface) return;
            var p=run.Surface;
            var session=p.GetComponent<SurfaceSession>();
            if(session.Restoring) return;
            if(phase==1)
            {
                if(!link.SetAboard(true,StationView.Hatch)) return;
                site=WorldSave.GardenPreview ? 1 : LandingSites.North;
                var volume=p.Ice.Volume;
                Check(link.Shift>0 && link.Progress.Complete==WorldSave.GardenPreview && volume.OpenWorld &&
                    link.Lab.HasDuo && link.OpenSites==6 && volume.ClearedTiles>0 &&
                    (volume.PlantedTiles==p.Tiles.Count)==WorldSave.GardenPreview,"restored terrain");
                Check(link.CanLaunch && (link.LandingIndex==site || link.SelectLanding(site)),"route");
                run.SaveWorld();
                Check(!Directory.Exists(dir),"preview wrote a checkpoint");
                link.Go(Stage.Planet);
                phase++;
                return;
            }
            if(!link.Running || run.InFlight || session.InFlight || !session.Ready) return;
            Check(p.LandingIndex==site && session.NearPad && session.ActiveTool==FieldTool.Duo,"arrival");
            Debug.Log($"QA PASS climate preview garden={WorldSave.GardenPreview} shift={link.Shift} site={site} dry={p.Ice.Volume.DryMass():F2}");
            Finish(0);
        }
        catch(Exception ex) { Debug.LogError("QA FAIL "+ex); Finish(1); }
    }
}
#endif
