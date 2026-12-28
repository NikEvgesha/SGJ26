using System.IO;
using LittlePlanet.RuntimeInput;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LittlePlanet.PlanetSystem
{
    // One session owns the Steam callbacks for the whole trip, including scene loads.
    [DefaultExecutionOrder(-80)]
    internal sealed partial class Expedition : MonoBehaviour
    {
        internal static Expedition Current { get; private set; }
        internal PlanetSteamSession Steam { get; private set; }
        internal ExpeditionLink Link { get; private set; }
        internal bool Loading { get; private set; }
        internal bool InFlight => session!=null && session.InFlight;
        internal bool ThirdPerson { get; set; }
        private FieldTool? preferredTool;
        internal FieldTool Equipped => preferredTool is FieldTool tool && Link.Lab.HasTool(tool)
            ? tool : Link.Lab.DefaultTool;
        internal bool WaterMode => Equipped==FieldTool.Water || Equipped==FieldTool.Duo && duoWater;
        private bool duoWater;

        internal void SelectTool(FieldTool tool,bool? water=null)
        {
            if (!Link.Lab.HasTool(tool)) return;
            preferredTool=tool;
            if (tool==FieldTool.Duo && water.HasValue) duoWater=water.Value;
        }
        internal bool WaterAnnounced { get; set; }
        internal static float Sensitivity => PlayerPrefs.GetFloat("LookSpeed",1);
        internal static int Fov => PlayerPrefs.GetInt("FieldOfView",73);
        private bool wasBackground;
        private int gameplayFrameRate;
#if DEVELOPMENT_BUILD
        private double previousFrame;
#endif
        private byte[] world;
        private bool legacyDepth;
        private bool ownsWorld;
        internal WorldSave PendingWorld { get; set; }
        internal string SaveMessage { get; private set; }
        internal bool SaveFailed { get; private set; }
        internal Planet Surface => surface;
        private Planet surface;
        private SurfaceSession session;
        private int seconds=30;

        internal static Expedition Open(int duration=30)
        {
            if (Current!=null) return Current;
            var root=new GameObject("Expedition");
            var run=root.AddComponent<Expedition>();
            DontDestroyOnLoad(root);
            Current=run;
            run.wasBackground=Application.runInBackground;
            run.gameplayFrameRate=Application.targetFrameRate;
            Application.runInBackground=true;
            run.UpdateFrameLimit();
            run.Steam=root.AddComponent<PlanetSteamSession>();
            run.Link=new ExpeditionLink(run.Steam,()=>Time.realtimeSinceStartupAsDouble);
            run.Link.Purchased+=run.SaveWorld;
            run.seconds=Mathf.Clamp(duration,1,86400);
            run.Link.Duration=run.seconds;
            root.AddComponent<BugReports>();
            FpsCounterText.CreateOverlay(root.transform);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            root.AddComponent<DeveloperPanel>();
#endif
            return run;
        }

        private static string SceneFor(Stage stage) => stage==Stage.Menu ? "MainMenu" : "SampleScene";

        private void UpdateFrameLimit()
        {
            // Keep Steam callbacks and the host simulation alive when tabbed out.
            if (Application.isEditor) return;
            int limit=!Application.isFocused ? 30 :
                Link==null || Link.Target==Stage.Menu || Link.Target==Stage.End ? 60 : gameplayFrameRate;
            if (gameplayFrameRate>0) limit=Mathf.Min(limit,gameplayFrameRate);
            if (Application.targetFrameRate!=limit) Application.targetFrameRate=limit;
        }

        private void Update()
        {
            UpdateFrameLimit();
#if DEVELOPMENT_BUILD
            double now=Time.realtimeSinceStartupAsDouble;
            if (previousFrame>0 && now-previousFrame>2)
                Debug.LogWarning($"[LittlePlanet] Frame gap {now-previousFrame:F2}s, stage={Link.Target}, loading={Loading}, focused={Application.isFocused}");
            previousFrame=now;
#endif
            var previous=Link.Target;
            Link.Tick(surface);
            // Capture before the first return vote, including an immediate solo return.
            if (previous==Stage.Planet && Link.Target==Stage.End && Link.Leader && surface!=null)
            {
                SaveIce();
                PlayLog.Event($"shift end melted={Link.Progress.Melted:0.00000} science={Link.Lab.Science}");
                SaveWorld();
            }
            if (Loading) return;
            var target=Link.Target;
            string scene=SceneFor(target);
            bool sameScene=SceneManager.GetActiveScene().name==scene;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (loadedEpoch!=Link.TestEpoch && target!=Stage.Menu) sameScene=false;
            loadedEpoch=Link.TestEpoch;
#endif
            if (sameScene)
            {
                if (session!=null && target!=Stage.Menu) session.Present(target);
                return;
            }
            if (target==Stage.Menu)
            {
                session=null;
                surface=null;
                ownsWorld=false;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                checkpoint=null;
                testClimate=null;
#endif
                ThirdPerson=false;
                preferredTool=null;
                duoWater=false;
                WaterAnnounced=false;
                world=null;
                legacyDepth=false;
                Link.Duration=seconds;
            }
            else if (SceneManager.GetActiveScene().name=="MainMenu")
            {
                SaveFailed=false;
                SaveMessage=null;
                // A disconnected guest briefly has no lobby and would otherwise look like a solo host.
                ownsWorld=target==Stage.Hub && Link.Leader;
                if (ownsWorld && PendingWorld!=null)
                {
                    Link.Restore(PendingWorld);
                    if (WorldSave.TreePreview) SelectTool(FieldTool.Water);
                    if (WorldSave.ClimatePreview) SelectTool(FieldTool.Duo);
                    world=PendingWorld.Ice;
                    legacyDepth=PendingWorld.LegacyDepth && world!=null;
                    // Older saves can cross the new threshold on load.
                    WaterAnnounced=Link.Lab.HasScanner;
                    SaveMessage=WorldSave.FlightPreview ? "Проверка полётов   ·   Мир не сохраняется" :
                        WorldSave.ClimatePreview ? "Климат   ·   Прогресс проверки не сохраняется" :
                        WorldSave.TreePreview ? "Первое дерево   ·   Прогресс проверки не сохраняется" : "Мир загружен";
                    PlayLog.Event(WorldSave.FlightPreview ? $"flight preview science={Link.Lab.Science}" : $"save loaded shift={Link.Shift}");
                }
                PendingWorld=null;
            }
            Steam.SetPublicDiscovery(false);
            Loading=true;
            PlayLog.Event("loading "+scene);
            Cursor.lockState=CursorLockMode.None;
            Cursor.visible=true;
            SceneManager.LoadSceneAsync(scene).completed+=_=>{
                Loading=false;
                PlayLog.Event("loaded "+scene);
                UiInputRuntime.EnsureEventSystem();
            };
        }

        internal void Arrive(Stage scene)
        {
            if (scene==Link.Target || scene==Stage.Planet && Link.Target==Stage.End) Link.Arrive();
        }

        internal void Leave()
        {
            Steam.Leave();
            Link.Go(Stage.Menu);
            PendingWorld=null;
            world=null;
        }

        internal void SaveWorld()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (Link.Lab.Tuning.Active) return;
#endif
            if (WorldSave.Preview || !ownsWorld || !Link.Leader || Link.Target is not (Stage.Hub or Stage.End)) return;
            try
            {
                WorldSave.Store(Link,world);
                PlayLog.Event($"saved shift={Link.Shift} bytes={world?.Length??0}");
                SaveFailed=false;
                SaveMessage="Мир сохранён   ·   "+System.DateTime.Now.ToString("HH:mm");
            }
            catch (System.Exception ex) when (ex is IOException or System.UnauthorizedAccessException or System.NotSupportedException)
            {
                SaveFailed=true;
                PlayLog.Event("save failed "+ex.GetType().Name);
                SaveMessage="Не удалось сохранить мир. Проверь место на диске.";
                Debug.LogWarning(SaveMessage+" "+ex.Message);
            }
        }

        // Keep the host's lossless block snapshot for subsequent hub purchases.
        private void SaveIce()
        {
            using var stream=new MemoryStream();
            using var w=new BinaryWriter(stream);
            w.Write(surface.WorldSeed);
            w.Write(surface.MountainSeed);
            var volume=surface.Ice.Volume;
            Link.GlobeMap=volume.CaptureGlobe();
            w.Write(volume.Removed);
            foreach (int id in volume.Modified) volume.WriteBlock(w,id);
            world=stream.ToArray();
        }

        internal void Attach(Planet planet,SurfaceSession surfaceSession)
        {
            surface=planet;
            session=surfaceSession;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (testClimate.HasValue)
            {
                PrepareTestSurface(planet);
                return;
            }
#endif
            if (Link.Leader && world!=null)
            {
                using var stream=new MemoryStream(world,false);
                using var r=new BinaryReader(stream);
                planet.LoadSurface(r.ReadInt32(),r.ReadInt32());
                planet.SetAtmosphere(Link.Progress.Atmosphere);
                planet.BiomassKg=Link.Progress.BiomassKg;
                var volume=planet.Ice.Volume;
                volume.OpenLatitudes(Link.Lab.Level(Research.Poles)>0);
                volume.Removed=r.ReadDouble();
                while (stream.Position<stream.Length) volume.ReadBlock(r,true);
                if (legacyDepth)
                {
                    // Preserve historical melt percentage without crediting a new shift.
                    volume.UpgradeDepth();
                    Link.Lab.RestoreVolume((float)volume.Removed);
                    SaveIce();
                    legacyDepth=false;
                }
                // Density data can be streamed immediately. Restore meshes in
                // small slices while the crew is still aboard the station.
                session.Restoring=true;
                planet.SetEquatorMelt(volume.MeltFraction);
                // The orbital snapshot in a pre-rebalance save may still show
                // exposed soil at sites that now have water. Rebuild from the
                // restored density fields before guests receive the map.
                if (Link.GlobeMap==null || Link.Progress.HasWater && !Link.Lab.HasScanner)
                    Link.GlobeMap=volume.CaptureGlobe();
            }
        }

        private void OnDestroy()
        {
            Link?.Dispose();
            Application.runInBackground=wasBackground;
            if (!Application.isEditor) Application.targetFrameRate=gameplayFrameRate;
            if (Current==this) Current=null;
        }
    }
}
