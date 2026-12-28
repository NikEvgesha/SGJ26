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
        internal const float WalkSpeed=2.45f;
        private Planet planet;
        private Camera view;
        private SurfaceNetwork net;
        internal PlanetSteamSession Steam { get; private set; }
        internal bool Restoring { get; set; }
        internal bool InFlight => inBay || hud!=null && hud.InFlight;
        private bool inBay;
        private float bayStart;
        internal bool Ready => net != null && net.Ready && net.CrewReady && run.Link.Running;
        internal int CrewSize => 1+(net?.Others.Count ?? 0);
        internal IEnumerable<ulong> Crew => net.Others.Keys;
        internal bool UsingBall => net?.LocalBall!=null;
        internal bool CanHeat { get; private set; }
        internal bool Firing { get; private set; }
        internal FieldTool ActiveTool => pose.tool;
        internal bool WaterMode => pose.watering;
        internal FirstIceGuide FirstIce { get; }=new();
        private string lockedTip;
        private float tipUntil;
        internal float TrialMetres { get; private set; }
        internal float TrialArrival { get; private set; }
        internal float TrialRemaining => trialGoal.sqrMagnitude<.5f ? -1 :
            Vector3.Angle(pose.up,trialGoal)*Mathf.Deg2Rad*planet.Radius;
        private Vector3 trialGoal;
        private bool measuring;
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
        internal Dictionary<ulong,SurfaceGear> Suits => crew;
        private readonly List<ulong> departed=new();
        private readonly List<GameObject> surfaceRoots=new();
        private StationScene station;
        private EclipseHud hud;
        private SurfaceLandmarks landmarks;
        private SurfaceFleet fleet;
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
            if (hud!=null && hud.InFlight) hud.TickFlight(run.Link,net.Ready && !net.Relocating &&
                !Restoring && (!run.Link.Running || net.CrewReady));
        }

        private void BeginShift()
        {
            // The planet is active again. Restore support before placing the crew and shuttle.
            planet.Ice.Volume.RestoreColliders();
            run.Link.Lab.Begin(planet);
            planet.SetAtmosphere(run.Link.Progress.Atmosphere);
            if (hud!=null) hud.BeginShift();
            inputActive=Firing=CanHeat=false;
            foreach (var avatar in crew.Values) avatar.Dispose();
            crew.Clear();
            pose=default;
            stride=0;
            lastHint=null;
            landmarks??=new SurfaceLandmarks(planet);
            landmarks.MoveTo(run.Link.LandingIndex);
            PadRequested=true;
            trialGoal=Vector3.zero;
            TrialMetres=0;
            TrialArrival=-1;
            view.fieldOfView=Expedition.Fov;
            tipUntil=0;
            FitTool();
            Land(planet.Landing);
            FirstIce.Begin(run.Link.Shift,planet.LandingIndex,WorldSave.Preview,measuring);
            run.Arrive(Stage.Planet);
        }

        private void Land(Vector3 up,SurfacePose? host=null)
        {
            if (host.HasValue) up=host.Value.up;
            heading=Vector3.ProjectOnPlane(planet.Sites.Look(planet.LandingIndex),up).normalized;
            if (heading.sqrMagnitude<.1f) heading=Vector3.Cross(Vector3.up,up).normalized;
            if (heading.sqrMagnitude<.1f) heading=Vector3.forward;
            bool besideHost=false;
            if (host.HasValue)
            {
                const int slots=PlanetSteamSession.PlayerLimit-1;
                int first=Mathf.Max(0,Steam.SpawnSlot-1);
                var center=up;
                // Try the assigned slot first, then the other sides of a tunnel.
                for (int i=0;i<slots;i++)
                {
                    var candidate=LandingSites.Slot(center,heading,1+(first+i)%slots,planet.Radius);
                    if (i==0) up=candidate;
                    if (!planet.Ice.TryLandBeside(host.Value,candidate,out height)) continue;
                    up=candidate;
                    besideHost=true;
                    break;
                }
                heading=Vector3.ProjectOnPlane(center,up).normalized;
            }
            else
            {
                up=LandingSites.Slot(up,heading,Steam.SpawnSlot,planet.Radius);
                heading=Vector3.ProjectOnPlane(heading,up).normalized;
            }
            measuring=PlanetLayout.Active.IsTrial;
            if (measuring && trialGoal==Vector3.zero) trialGoal=TrialDestination();
            pose.up=up;
            pose.crouch=0;
            // The basic burner's 2.15 m reach needs at least 24° towards the ice.
            pitch=pose.tool==FieldTool.Burner ? 31 : 19;
            falling=0;
            if (!besideHost) height=planet.Ice.Ground(up);
            if (host.HasValue)
            {
                var toward=host.Value.Eye-up*(height+PlanetIce.EyeHeight);
                pitch=Mathf.Clamp(Vector3.Angle(toward,up)-90,-65,65);
                PlayLog.Event($"joined live shift hostDistance={toward.magnitude:0.0} sameLevel={besideHost}");
            }
            // Frame the bundled example at landing. Regular expeditions retain their heading.
            if (WorldSave.TreePreview && planet.Ice.Volume.TryGetTree(out var root))
            {
                pose.height=height;
                var aim=root-pose.Eye;
                var flat=Vector3.ProjectOnPlane(aim,up);
                if (flat.sqrMagnitude>.001f) heading=flat.normalized;
                pitch=Mathf.Clamp(Vector3.Angle(aim,up)-90,-82,86);
            }
            landmarks.PlaceShuttle(true);
            Look();
        }

        // A common, reproducible destination for all spawn slots. The pilot can
        // set the heading once, with no teleport or assistance during the run.
        private Vector3 TrialDestination()
        {
            var map=PlanetLayout.Active;
            var best=-2f;
            var result=Vector3.zero;
            foreach (var tile in planet.Tiles)
            {
                if (!map.Wet(tile.Index) || !planet.Ice.InBelt(tile.Center)) continue;
                var point=tile.Center.normalized;
                float dot=Vector3.Dot(planet.Landing,point);
                if (dot<=best) continue;
                best=dot;
                result=point;
            }
            return result;
        }

        internal void FaceTrialDestination()
        {
            if (!measuring || trialGoal==Vector3.zero) return;
            var tangent=Vector3.ProjectOnPlane(trialGoal,pose.up);
            if (tangent.sqrMagnitude>.000001f) heading=tangent.normalized;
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
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            speed*=run.Link.Lab.Tuning.Factor(DeveloperBalance.Speed);
#endif
            float before=height;
            height=planet.Ice.Move(ref pose.up,height,step.normalized*(WalkSpeed*speed*dt),dt,ref falling,jump,pose.crouch);
            // Tangential travel excludes vertical drops through melted ice.
            if (measuring)
            {
                TrialMetres+=(pose.up-old).magnitude*(before+height)*.5f;
                if (TrialArrival<0 && trialGoal!=Vector3.zero && run.Link.Running &&
                    (pose.up-trialGoal).sqrMagnitude*planet.Radius*planet.Radius<1)
                    TrialArrival=run.Link.Duration-run.Link.Remaining;
            }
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

        // The launch ring covers the full eight-player formation, including
        // the guest on the far side. Check the actual poses again on confirm.
        private bool InRange(SurfacePose player) =>
            (player.up*player.height-landmarks.Pad).sqrMagnitude<=9*9;
        internal Vector3 ShuttlePad => landmarks.Pad;
        internal bool NearPad => InRange(pose);
        internal bool PadRequested { get; private set; }
        internal int Gathered()
        {
            int count=NearPad ? 1 : 0;
            foreach (var other in net.Others)
                if (run.Link.Connected(other.Key) && Time.unscaledTime-other.Value.received<.65f &&
                    InRange(other.Value)) count++;
            return count;
        }

        private void TransferControls(Keyboard keys)
        {
            var link=run.Link;
            if (!link.CanPlot || keys==null) return;
            if (!NearPad)
            {
                if (link.Leader && link.Course>=0) link.PlotCourse(-1);
                if (keys.fKey.wasPressedThisFrame) PadRequested=!PadRequested;
                return;
            }
            if (!link.Leader) return;
            if (keys.fKey.wasPressedThisFrame)
            {
                int next=link.Course+1;
                if (next==link.LandingIndex) next++;
                link.PlotCourse(next>=link.OpenSites ? -1 : next);
            }
            else if (link.Course>=0 && keys.eKey.wasPressedThisFrame)
                link.Transfer(Gathered());
        }

        private void Relocate()
        {
            var link=run.Link;
            int from=planet.LandingIndex, to=link.LandingIndex;
            PadRequested=true;
            FirstIce.Dismiss();
            landmarks.MoveTo(to);
            net.Relocate();
            pose.firing=Firing=CanHeat=false;
            tipUntil=stride=0;
            lastHint=null;
            planet.SetBrushHint(null);
            Land(planet.Landing);
            if (hud!=null) hud.ShowTransfer(link.Sites.Name(from),link.Sites.Name(to));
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
            bool playing=Application.isFocused && !planet.MenuOpen && !Steam.OverlayActive && Ready && !InFlight;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (DeveloperPanel.Blocked) playing=false;
#endif
            if (playing) TransferControls(Keyboard.current);
            if (Ready && run.Link.Transferred && run.Link.LandingIndex!=planet.LandingIndex) Relocate();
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
            bool face=measuring && playing && keys!=null && keys.gKey.wasPressedThisFrame;
            if (face) FaceTrialDestination();
            Walk(input.Move,control && !face ? mouse.delta.ReadValue()*Expedition.Sensitivity : Vector2.zero,dt,
                input.Jump,input.Sprint,input.Crouch);
            inputActive=playing;
            if (playing && keys!=null && (keys.bKey.wasPressedThisFrame || keys.vKey.wasPressedThisFrame))
                net.BallAction(pose,keys.vKey.wasPressedThisFrame);
            bool trigger=control && !UsingBall && mouse.leftButton.isPressed;
            if (trigger!=pose.firing)
                PlayLog.Event($"trigger={trigger} tool={pose.tool} water={pose.watering} at={Feet:F1} permitted={CanHeat}");
            pose.firing=trigger;
            net.Step(pose,dt);
            bool snow=UsingBall;
            planet.Ice.Volume.DrawBalls(run.Link.LocalPeerId,pose,net.Others);
            landmarks.PlaceShuttle();
            if (run.Link.Lab.Level(Research.ThermalFleet)>0)
            {
                fleet??=new SurfaceFleet(planet);
                fleet.Tick(run.Link,Feet);
            }
            var ice=planet.Ice;
            var spec=run.Link.Lab.Tool(pose.tool,pose.watering);
            Vector3 contact=pose.Eye+pose.look*spec.Reach;
            bool allowed=false;
            bool hit=!snow && (pose.watering
                ? ice.AimWater(pose.Eye,pose.look,out contact,out allowed,spec)
                : ice.Aim(pose.Eye,pose.look,out contact,out allowed,spec.Reach));
            CanHeat=allowed && hit;
            Firing=pose.firing && CanHeat;
            if (FirstIce.Active)
            {
                if (snow || pose.tool!=FieldTool.Burner || Firing || run.Link.Stats.Melted(run.Link.LocalPeerId)>0 ||
                    playing && keys!=null && keys.hKey.wasPressedThisFrame) FirstIce.Dismiss();
                else FirstIce.Tick(ice,pose.Eye,pose.up,heading,spec.Reach,Time.unscaledDeltaTime,
                    playing && !Restoring && Time.unscaledTime>=tipUntil && BugReportWindow.Current==null);
            }
            string hint=net.BallHint(pose) ?? (Time.unscaledTime<tipUntil ? lockedTip :
                !CanHeat && !ice.InBelt(pose.up) ? EquatorHint() :
                pose.watering ? !hit ? "Направьте струю на открытую почву" :
                !allowed ? "Нужна открытая суша   ·   Растопите лёд до почвы" :
                GardenHint(ice,contact,spec.Radius) :
                !hit ? HeatHint(ice,contact,spec.Reach) : !allowed ? EquatorHint() :
                Firing ? "" : "Зажмите ЛКМ, чтобы плавить лёд");
            if (hint!=lastHint) planet.SetBrushHint(lastHint=hint);
            var target=transform.TransformPoint(contact);
            var visual=pose;
            visual.firing=Firing;
            visual.usingBall=snow;
            bool third=playerView.Place(run.ThirdPerson,pose.Eye,visual,target);
            torch.Visible(!third && !snow);
            if (!third && !snow) torch.Hand(stride,input.Move.sqrMagnitude>0 && falling==0,Firing,target);
            ShowCrew();
        }

        private int shownGrowth=-1;
        private string growthHint;

        private string GardenHint(PlanetIce ice,Vector3 contact,float radius)
        {
            var volume=ice.Volume;
            if (volume.TryGetTree(out var root))
            {
                if ((root-contact).sqrMagnitude<=radius*radius)
                {
                    if (volume.TreeProgress>=1) return "Дерево расцвело   ·   Его видно с орбиты";
                    int percent=Mathf.FloorToInt(volume.TreeProgress*100);
                    if (shownGrowth!=percent)
                    {
                        shownGrowth=percent;
                        growthHint=$"Саженец   {percent} %   ·   Удерживайте ЛКМ у корней";
                    }
                    return growthHint;
                }
            }
            else if (volume.TreeProgress==0)
            {
                if (volume.NearShuttle(contact)) return "Выберите место для дерева в стороне от площадки";
                bool full=volume.Saturated(contact,out bool low);
                if (low) return "Здесь поднимется вода   ·   Полейте землю повыше";
                if (full) return "Расширьте лунку по краям и полейте центр";
                return Firing ? "Держите струю на одном месте до появления ростка" :
                    "Первое дерево   ·   Зажмите ЛКМ и поливайте одно место";
            }
            if (ice.Saturated(contact)) return "Трава выросла. Полейте рядом";
            return Firing ? "Полив   ·   Ведите струю по почве" : "Зажмите ЛКМ, чтобы полить почву";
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
            var spray=run.Link.Lab.Tool(tool,true);
            if (!ice.AimWater(pose.Eye,pose.look,out var bed,out bool fertile,spray) || !fertile)
                return "Направьте инструмент на лёд";
            if (ice.Volume.TryGetTree(out var root) && ice.Volume.TreeProgress<1 &&
                (bed-root).sqrMagnitude<=spray.Radius*spray.Radius)
                return tool==FieldTool.Duo ? "ПКМ   ·   Полейте саженец" : "3   ·   Полейте саженец";
            if (ice.Volume.TreeProgress==0 && ice.Volume.NearShuttle(bed))
                return "Для дерева отойдите в стороне от площадки";
            bool full=ice.Volume.Saturated(bed,out bool low);
            if (ice.Volume.TreeProgress==0 && low) return "Для дерева ищите место выше будущего берега";
            if (full) return ice.Volume.TreeProgress==0
                ? "Расширьте проталину и полейте траву ещё раз" : "Трава выросла. Плавьте лёд рядом";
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
                remote.usingBall=ice.Volume.ControlledBall(pair.Key)!=null;
                var eye=remote.Eye;
                avatar.Equip(remote.tool,remote.watering,remote.rank);
                var spec=run.Link.Lab.Tool(remote.tool,remote.watering);
                var hit=eye+remote.look*spec.Reach;
                bool allowed;
                remote.firing=!remote.usingBall && remote.firing && Time.unscaledTime-remote.received<.24f &&
                    (remote.watering ? ice.AimWater(eye,remote.look,out hit,out allowed,spec) :
                        ice.Aim(eye,remote.look,out hit,out allowed,spec.Reach)) && allowed;
                avatar.Place(eye,remote,transform.TransformPoint(hit));
            }
        }

        private void OnDestroy()
        {
            net?.Dispose();
            landmarks?.Dispose();
            fleet?.Dispose();
            playerView?.Dispose();
            torch?.Dispose();
            foreach (var avatar in crew.Values) avatar.Dispose();
            if (view==null) return;
            Cursor.lockState=CursorLockMode.None;
            Cursor.visible=true;
        }
    }
}
