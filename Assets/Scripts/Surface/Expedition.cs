using System.IO;
using LittlePlanet.RuntimeInput;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LittlePlanet.PlanetSystem
{
    // One session owns the Steam callbacks for the whole trip, including scene loads.
    [DefaultExecutionOrder(-80)]
    internal sealed class Expedition : MonoBehaviour
    {
        internal static Expedition Current { get; private set; }
        internal PlanetSteamSession Steam { get; private set; }
        internal ExpeditionLink Link { get; private set; }
        internal bool Loading { get; private set; }
        internal bool ThirdPerson { get; set; }
        internal bool WaterAnnounced { get; set; }
        internal static float Sensitivity => PlayerPrefs.GetFloat("LookSpeed",1);
        internal static int Fov => PlayerPrefs.GetInt("FieldOfView",73);
        private bool wasBackground;
        private int gameplayFrameRate;
#if DEVELOPMENT_BUILD
        private double previousFrame;
#endif
        private byte[] world;
        private bool ownsWorld;
        internal WorldSave PendingWorld { get; set; }
        internal string SaveMessage { get; private set; }
        internal bool SaveFailed { get; private set; }
        private Planet surface;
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
            return run;
        }

        private static string SceneFor(Stage stage) => stage switch
        {
            Stage.Menu=>"MainMenu",
            Stage.Hub=>"OrbitalHub",
            _=>"SampleScene"
        };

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
                Link.Progress=new PlanetProgress(surface.Ice.Volume.GlobalMeltFraction,
                    surface.Atmosphere,surface.BiomassKg);
                SaveIce();
                SaveWorld();
            }
            if (Loading) return;
            var target=Link.Target;
            string scene=SceneFor(target);
            if (SceneManager.GetActiveScene().name==scene) return;
            if (target==Stage.Menu)
            {
                ownsWorld=false;
                ThirdPerson=false;
                WaterAnnounced=false;
                world=null;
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
                    world=PendingWorld.Ice;
                    WaterAnnounced=Link.Progress.HasWater;
                    SaveMessage="Мир загружен";
                }
                PendingWorld=null;
            }
            Steam.SetPublicDiscovery(false);
            Loading=true;
            Cursor.lockState=CursorLockMode.None;
            Cursor.visible=true;
            SceneManager.LoadSceneAsync(scene).completed+=_=>{
                Loading=false;
                UiInputRuntime.EnsureEventSystem();
            };
        }

        internal void Arrive(Stage scene)
        {
            if (SceneFor(scene)==SceneFor(Link.Target)) Link.Arrive();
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
            if (!ownsWorld || !Link.Leader || Link.Target is not (Stage.Hub or Stage.End)) return;
            try
            {
                WorldSave.Store(Link,world);
                SaveFailed=false;
                SaveMessage="Мир сохранён   ·   "+System.DateTime.Now.ToString("HH:mm");
            }
            catch (System.Exception ex) when (ex is IOException or System.UnauthorizedAccessException or System.NotSupportedException)
            {
                SaveFailed=true;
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

        internal void Land(Planet planet)
        {
            surface=planet;
            if (Link.Leader && world!=null)
            {
                using var stream=new MemoryStream(world,false);
                using var r=new BinaryReader(stream);
                planet.LoadSurface(r.ReadInt32(),r.ReadInt32());
                planet.SetAtmosphere(Link.Progress.Atmosphere);
                planet.BiomassKg=Link.Progress.BiomassKg;
                var volume=planet.Ice.Volume;
                volume.Removed=r.ReadDouble();
                while (stream.Position<stream.Length) volume.ReadBlock(r,true);
                volume.Flush();
                planet.SetEquatorMelt(volume.MeltFraction);
                world=null;
            }
            Link.Lab.Begin(planet);
            Arrive(Stage.Planet);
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
