using System.Collections.Generic;
using UnityEngine;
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
        internal bool Ready => net != null && net.Ready;
        internal int CrewSize => 1+(net?.Others.Count ?? 0);
        internal IEnumerable<ulong> Crew => net.Others.Keys;
        internal bool CanHeat { get; private set; }
        internal bool Firing { get; private set; }
        internal bool UsingLance => pose.lance;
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
            net=new SurfaceNetwork(planet,run.Link);
            net.Land+=Land;
            run.Land(planet);
            pose.lance=run.Link.Lab.HasLance;
            torch.Equip(pose.lance);
            Land(planet.Landing);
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
            pitch=27;
            falling=0;
            height=planet.Ice.Ground(up);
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
            float dt=Mathf.Min(Time.deltaTime,.075f);
            bool playing=Application.isFocused && !planet.MenuOpen && !Steam.OverlayActive && Ready;
            if (!Application.isBatchMode && (playing!=inputActive || playing && Cursor.lockState!=CursorLockMode.Locked))
            {
                Cursor.lockState=playing ? CursorLockMode.Locked : CursorLockMode.None;
                Cursor.visible=!playing;
            }
            var keys=Keyboard.current;
            if (playing && keys!=null && run.Link.Lab.HasLance)
            {
                if (keys.digit1Key.wasPressedThisFrame) pose.lance=false;
                if (keys.digit2Key.wasPressedThisFrame) pose.lance=true;
                torch.Equip(pose.lance);
            }
            var input=playing && keys!=null ? new FpsInput(keys) : default;
            if (input.ToggleView) run.ThirdPerson=!run.ThirdPerson;
            var mouse=Mouse.current;
            bool control=playing && inputActive && mouse!=null;
            Walk(input.Move,control ? mouse.delta.ReadValue()*Expedition.Sensitivity : Vector2.zero,dt,
                input.Jump,input.Sprint,input.Crouch);
            inputActive=playing;
            pose.firing=control && mouse.leftButton.isPressed;
            net.Step(pose,dt);
            var ice=planet.Ice;
            bool hit=ice.Aim(pose.Eye,pose.look,out var contact,out bool allowed,run.Link.Lab.Tool(pose.lance).Reach);
            CanHeat=allowed;
            Firing=pose.firing && allowed;
            string hint=!Ready ? "Синхронизация планеты…" :
                !hit ? "Направь луч на лёд" : !allowed ? "Слишком прочный лёд за пределами экватора" :
                Firing ? "" : "Зажми ЛКМ, чтобы плавить лёд";
            if (hint!=lastHint) planet.SetBrushHint(lastHint=hint);
            var target=transform.TransformPoint(contact);
            var visual=pose;
            visual.firing=Firing;
            bool third=playerView.Place(run.ThirdPerson,pose.Eye,visual,target);
            torch.Visible(!third);
            if (!third) torch.Hand(stride,input.Move.sqrMagnitude>0 && falling==0,Firing,target);
            ShowCrew();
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
                avatar.Equip(remote.lance);
                float reach=run.Link.Lab.Tool(remote.lance).Reach;
                var hit=eye+remote.look*reach;
                remote.firing=remote.firing && Time.unscaledTime-remote.received<.24f &&
                    ice.Aim(eye,remote.look,out hit,out bool allowed,reach) && allowed;
                avatar.Place(eye,remote,transform.TransformPoint(hit));
            }
        }

        private void OnDestroy()
        {
            net?.Dispose();
            playerView?.Dispose();
            torch?.Dispose();
            foreach (var avatar in crew.Values) avatar.Dispose();
            if (view==null) return;
            Cursor.lockState=CursorLockMode.None;
            Cursor.visible=true;
        }
    }
}
