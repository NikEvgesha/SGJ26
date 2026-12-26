using System.Collections.Generic;
using LittlePlanet.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace LittlePlanet.PlanetSystem
{
    [DefaultExecutionOrder(110)]
    internal sealed class SurfaceSession : MonoBehaviour
    {
        private Planet planet;
        private Camera view;
        private SurfaceNetwork net;
        internal PlanetSteamSession Steam { get; private set; }
        internal bool Restoring { get; set; }
        internal bool InFlight => inBay || hud!=null && hud.InFlight;
        private bool inBay;
        private float bayStart;
        internal bool Ready => net != null && net.Ready && run.Link.Running;
        internal int CrewSize => 1+(net?.Others.Count ?? 0);
        internal IEnumerable<ulong> Crew => net.Others.Keys;
        internal bool CanHeat { get; private set; }
        internal bool Firing { get; private set; }
        internal FieldTool ActiveTool => pose.tool;
        internal bool WaterMode => pose.watering;
        private string lockedTip;
        private float tipUntil;
        internal Vector3 Feet => pose.up*pose.height;
        internal Camera View => view;
        private SurfacePose pose;
        private Vector3 heading;
        private float pitch, height, stride, falling;
        private bool inputActive;
        private Expedition run;
        private string lastHint;
        private SurfaceGear torch;
        private PlayerView playerView;
        private readonly Dictionary<ulong,SurfaceGear> crew=new();
        private readonly List<ulong> departed=new();
        private readonly List<GameObject> surfaceRoots=new();
        private StationScene station;
        private EclipseHud hud;
        private SurfaceLandmarks landmarks;
        private uint? presented;

        private void Awake()
        {
            planet=GetComponent<Planet>();
            run=Expedition.Open();
            Steam=run.Steam;
        }

        private void Start()
        {
            view=Camera.main;
            view.nearClipPlane=.018f;
            view.fieldOfView=Expedition.Fov;
            view.orthographic=false;
            torch=new SurfaceGear(view.transform,true);
            playerView=new PlayerView(transform,view,false);
            run.Attach(planet,this);
            net=new SurfaceNetwork(planet,run.Link);
            net.Land+=Land;
            station=FindFirstObjectByType<StationScene>(FindObjectsInactive.Include);
            hud=FindFirstObjectByType<EclipseHud>();
            // Capture the active surface scene before building any station UI.
            // This also covers the runtime HUD and the legacy scene controllers.
            foreach (var root in gameObject.scene.GetRootGameObjects())
                if (root.activeSelf && !root.TryGetComponent<EventSystem>(out _)) surfaceRoots.Add(root);
            if (run.Link.Target!=Stage.Menu) Present(run.Link.Target);
        }

        // Driven by Expedition even when the surface hierarchy is inactive.
        internal void Present(Stage stage)
        {
            bool hub=stage==Stage.Hub;
            if (presented!=run.Link.Visit)
            {
                bool travel=presented.HasValue || stage==Stage.Planet;
                bool leaving=stage==Stage.Planet && presented.HasValue && station!=null && station.isActiveAndEnabled;
                if (leaving)
                {
                    if (!station.DockReady) return;
                    // Announce the new visit now, so all peers can depart together.
                    // Only the surface readiness barrier may start the shift clock.
                    if (!inBay)
                    {
                        bayStart=Time.unscaledTime;
                        inBay=true;
                        run.Arrive(Stage.Planet);
                    }
                    float t=Mathf.Clamp01((Time.unscaledTime-bayStart)/EclipseHud.FlightDuration);
                    station.Transit(t,false);
                    if (t<1) return;
                }
                inBay=false;
                presented=run.Link.Visit;
                BugReportWindow.Current?.Close();
                net.ResetPlayers();
                if (station!=null && !hub) station.gameObject.SetActive(false);
                foreach (var root in surfaceRoots)
                    if (root!=null) root.SetActive(!hub);
                if (hub)
                    station.gameObject.SetActive(true);
                else
                    BeginShift();
                if (travel && hub)
                {
                    bayStart=Time.unscaledTime;
                    inBay=true;
                }
                else if (travel && hud!=null && (!leaving || Steam.HasLobby || !net.Ready || Restoring))
                    hud.ShowFlight(false,leaving);
                PlayLog.Event($"present stage={stage} visit={presented}");
            }
            if (Restoring && planet.Ice.Volume.RestoreMeshes(Time.realtimeSinceStartupAsDouble+.003))
            {
                Restoring=false;
                if (!hub) Land(planet.Landing);
            }
            if (hub && Steam.HasLobby) net.Step(default,0);
            if (inBay && hub)
            {
                float t=Mathf.Clamp01((Time.unscaledTime-bayStart)/StationView.ArrivalDuration);
                // A late join directly on the surface activates OrbitalHub for the
                // first time here. Its Start runs on the next frame.
                if (!station.DockReady)
                {
                    bayStart=Time.unscaledTime;
                    return;
                }
                station.Transit(t,true);
                if (t>=1) inBay=false;
            }
            if (hud!=null && hud.InFlight) hud.TickFlight(run.Link,net.Ready && !Restoring);
        }

        private void BeginShift()
        {
            run.Link.Lab.Begin(planet);
            if (hud!=null) hud.BeginShift();
            inputActive=Firing=CanHeat=false;
            foreach (var avatar in crew.Values) avatar.Dispose();
            crew.Clear();
            pose=default;
            stride=0;
            lastHint=null;
            landmarks??=new SurfaceLandmarks(planet);
            view.fieldOfView=Expedition.Fov;
            tipUntil=0;
            FitTool();
            Land(planet.Landing);
            run.Arrive(Stage.Planet);
        }

        private void Land(Vector3 up)
        {
            heading=Vector3.Cross(Vector3.up,up).normalized;
            if (heading.sqrMagnitude<.1f) heading=Vector3.forward;
            if (Steam.HasLobby && !Steam.IsHost)
            {
                float angle=360f*(Steam.SpawnSlot-1)/(PlanetSteamSession.PlayerLimit-1);
                var offset=Quaternion.AngleAxis(angle,up)*heading;
                up=(up+offset*(1.45f/planet.Radius)).normalized;
                heading=Vector3.ProjectOnPlane(heading,up).normalized;
            }
            pose.up=up;
            pose.crouch=0;
            // The basic burner's 2.15 m reach needs at least 24° towards the ice.
            pitch=pose.tool==FieldTool.Burner ? 31 : 19;
            falling=0;
            height=planet.Ice.Ground(up);
            landmarks.PlaceShuttle(true);
            Look();
        }

        private void Look()
        {
            pose.height=height;
            pose.look=Quaternion.AngleAxis(pitch,Vector3.Cross(pose.up,heading))*heading;
        }

        internal void Walk(Vector2 movement,Vector2 mouse,float dt,bool jump=false,bool sprint=false,bool crouch=false)
        {
            heading=Quaternion.AngleAxis(mouse.x*.105f,pose.up)*heading;
            pitch=Mathf.Clamp(pitch-mouse.y*.105f,-82,86);
            var old=pose.up;
            Vector3 step=heading*movement.y+Vector3.Cross(old,heading)*movement.x;
            // Stay low until the full helmet fits under the cave roof.
            if (crouch || pose.crouch==0 || planet.Ice.CanStand(old,height))
                pose.crouch=FpsInput.Stance(pose.crouch,crouch,dt);
            float speed=FpsInput.Speed(sprint,pose.crouch,run.Link.Lab.SprintFactor);
            height=planet.Ice.Move(ref pose.up,height,step.normalized*(2.45f*speed*dt),dt,ref falling,jump,pose.crouch);
            heading=Vector3.ProjectOnPlane(Quaternion.FromToRotation(old,pose.up)*heading,pose.up).normalized;
            if (movement.sqrMagnitude>0 && falling==0) stride+=dt*9*speed;
            Look();
        }

        private void FitTool()
        {
            pose.tool=run.Equipped;
            pose.watering=run.WaterMode;
            pose.rank=run.Link.Lab.Rank(pose.tool);
            torch.Equip(pose.tool,pose.watering,pose.rank);
        }

        private void ChooseTool(Keyboard keys,Mouse mouse)
        {
            var lab=run.Link.Lab;
            var next=pose.tool;
            if (keys!=null && keys.digit1Key.wasPressedThisFrame) next=FieldTool.Burner;
            else if (keys!=null && keys.digit2Key.wasPressedThisFrame) next=FieldTool.Lance;
            else if (keys!=null && keys.digit3Key.wasPressedThisFrame) next=FieldTool.Water;
            else if (keys!=null && keys.digit4Key.wasPressedThisFrame) next=FieldTool.Duo;
            else if (mouse!=null && mouse.scroll.ReadValue().y!=0)
                next=FieldGuide.Cycle(lab,next,mouse.scroll.ReadValue().y<0 ? 1 : -1);
            else if (next==FieldTool.Duo && mouse!=null && mouse.rightButton.wasPressedThisFrame)
            {
                run.SelectTool(next,!pose.watering);
                FitTool();
                tipUntil=0;
                return;
            }
            if (next==pose.tool) return;
            if (!lab.HasTool(next))
            {
                lockedTip=FieldGuide.Name(next)+"    ·    "+FieldGuide.Need(lab,next,planet.BiomassKg,
                    (float)planet.Ice.Volume.Removed,run.Link.Stats.ExpectedScience(lab));
                tipUntil=Time.unscaledTime+2;
                return;
            }
            tipUntil=0;
            run.SelectTool(next);
            FitTool();
            PlayLog.Event("tool="+next);
        }

        private void LateUpdate()
        {
            if (run.Loading || run.Link.Target!=Stage.Planet)
            {
                if (!run.Loading && run.Link.Target==Stage.End)
                {
                    // Finish any queued reliable blocks, but apply no more heat.
                    pose.firing=false;
                    net.Step(pose,0);
                }
                if (inputActive)
                {
                    Cursor.lockState=CursorLockMode.None;
                    Cursor.visible=true;
                    inputActive=false;
                }
                playerView.Hide();
                torch.Visible(false);
                return;
            }
            net.CheckRoom();
            if (!Ready || InFlight)
            {
                pose.firing=false;
                net.Step(pose,0);
                if (net.Ready && !Restoring && (hud==null || hud.LandingAllowed)) run.Link.ConfirmLanding();
                playerView.Place(false,pose.Eye,pose,default);
                torch.Visible(false);
                return;
            }
            float dt=Mathf.Min(Time.deltaTime,.075f);
            bool playing=Application.isFocused && !planet.MenuOpen && !Steam.OverlayActive && Ready;
            if (!Application.isBatchMode && (playing!=inputActive || playing && Cursor.lockState!=CursorLockMode.Locked))
            {
                Cursor.lockState=playing ? CursorLockMode.Locked : CursorLockMode.None;
                Cursor.visible=!playing;
            }
            var keys=Keyboard.current;
            if (playing) ChooseTool(keys,Mouse.current);
            var input=playing && keys!=null ? new FpsInput(keys) : default;
            if (input.ToggleView) run.ThirdPerson=!run.ThirdPerson;
            var mouse=Mouse.current;
            bool control=playing && inputActive && mouse!=null;
            Walk(input.Move,control ? mouse.delta.ReadValue()*Expedition.Sensitivity : Vector2.zero,dt,
                input.Jump,input.Sprint,input.Crouch);
            inputActive=playing;
            bool trigger=control && mouse.leftButton.isPressed;
            if (trigger!=pose.firing)
                PlayLog.Event($"trigger={trigger} tool={pose.tool} water={pose.watering} at={Feet:F1} permitted={CanHeat}");
            pose.firing=trigger;
            net.Step(pose,dt);
            landmarks.PlaceShuttle();
            var ice=planet.Ice;
            var spec=run.Link.Lab.Tool(pose.tool,pose.watering);
            Vector3 contact;
            bool allowed;
            bool hit=pose.watering
                ? ice.AimWater(pose.Eye,pose.look,out contact,out allowed,spec)
                : ice.Aim(pose.Eye,pose.look,out contact,out allowed,spec.Reach);
            CanHeat=allowed && hit;
            Firing=pose.firing && CanHeat;
            string hint=Time.unscaledTime<tipUntil ? lockedTip :
                !CanHeat && !ice.InBelt(pose.up) ? EquatorHint() :
                pose.watering ? !hit ? "Направьте струю на открытую почву" :
                !allowed ? "Нужна открытая суша   ·   Растопите лёд до почвы" :
                ice.Saturated(contact) ? "Трава выросла. Полейте рядом" :
                Firing ? "Полив   ·   Ведите струю по почве" : "Зажмите ЛКМ, чтобы полить почву" :
                !hit ? HeatHint(ice,contact,spec.Reach) : !allowed ? EquatorHint() :
                Firing ? "" : "Зажмите ЛКМ, чтобы плавить лёд";
            if (hint!=lastHint) planet.SetBrushHint(lastHint=hint);
            var target=transform.TransformPoint(contact);
            var visual=pose;
            visual.firing=Firing;
            bool third=playerView.Place(run.ThirdPerson,pose.Eye,visual,target);
            torch.Visible(!third);
            if (!third) torch.Hand(stride,input.Move.sqrMagnitude>0 && falling==0,Firing,target);
            ShowCrew();
        }

        private string EquatorHint()
        {
            var toward=Vector3.ProjectOnPlane(pose.up.y>0 ? Vector3.down : Vector3.up,pose.up);
            float forward=Vector3.Dot(heading,toward);
            float right=Vector3.Dot(Vector3.Cross(pose.up,heading),toward);
            if (Mathf.Abs(forward)>=Mathf.Abs(right))
                return forward>=0 ? "К экватору   ·   W вперёд" : "К экватору   ·   S назад";
            return right>=0 ? "К экватору   ·   D вправо" : "К экватору   ·   A влево";
        }

        private string HeatHint(PlanetIce ice,Vector3 contact,float reach)
        {
            // A heat ray stopped short by the bed has opened a patch for watering.
            if ((contact-pose.Eye).sqrMagnitude>=reach*reach-.001f)
                return "Направьте инструмент на лёд";
            if (!run.Link.Lab.HasWater) return "Плавьте стенку шахты   ·   Пробел, чтобы выбраться";
            var tool=pose.tool==FieldTool.Duo ? FieldTool.Duo : FieldTool.Water;
            if (!ice.AimWater(pose.Eye,pose.look,out var bed,out bool fertile,run.Link.Lab.Tool(tool,true)) || !fertile)
                return "Направьте инструмент на лёд";
            if (ice.Saturated(bed)) return "Трава выросла. Плавьте лёд рядом";
            return tool==FieldTool.Duo ? "ПКМ   ·   Переключитесь на полив" : "3   ·   Полейте открытую почву";
        }

        private void ShowCrew()
        {
            departed.Clear();
            foreach (var id in crew.Keys) if (!net.Others.ContainsKey(id)) departed.Add(id);
            foreach (var id in departed)
            {
                crew[id].Dispose();
                crew.Remove(id);
            }
            var ice=planet.Ice;
            foreach (var pair in net.Others)
            {
                if (!crew.TryGetValue(pair.Key,out var avatar))
                {
                    avatar=new SurfaceGear(transform,false);
                    crew.Add(pair.Key,avatar);
                }
                var remote=pair.Value;
                var eye=remote.Eye;
                avatar.Equip(remote.tool,remote.watering,remote.rank);
                var spec=run.Link.Lab.Tool(remote.tool,remote.watering);
                var hit=eye+remote.look*spec.Reach;
                bool allowed;
                remote.firing=remote.firing && Time.unscaledTime-remote.received<.24f &&
                    (remote.watering ? ice.AimWater(eye,remote.look,out hit,out allowed,spec) :
                        ice.Aim(eye,remote.look,out hit,out allowed,spec.Reach)) && allowed;
                avatar.Place(eye,remote,transform.TransformPoint(hit));
            }
        }

        private void OnDestroy()
        {
            net?.Dispose();
            landmarks?.Dispose();
            playerView?.Dispose();
            torch?.Dispose();
            foreach (var avatar in crew.Values) avatar.Dispose();
            if (view==null) return;
            Cursor.lockState=CursorLockMode.None;
            Cursor.visible=true;
        }
    }
}
