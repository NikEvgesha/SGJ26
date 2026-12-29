using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    internal enum Stage : byte { Menu, Hub, Planet, End }

    // This visit only. Late arrivals see the same departure advice as the host.
    [Flags]
    internal enum HubPurchase : byte { None=0, Upgrade=1, Lance=2, Scanner=4, Water=8, Duo=16 }

    internal readonly struct PlanetProgress
    {
        internal readonly float Melted, Atmosphere, BiomassKg;
        internal bool HasWater => Melted>=IceOcean.UnlockFraction && PlanetLayout.Active.HasWater;
        internal readonly float Green, AutoIce, AutoGrowth;
        internal readonly int AutoScience;
        internal bool Complete => Melted>=1 && Green>=1;
        internal float TemperatureC => Mathf.Lerp(-60f,15f,.6f*Mathf.Sqrt(Melted)+.4f*Mathf.Sqrt(Green));
        internal const int Bytes=7*sizeof(float);

        internal PlanetProgress(float melted,float atmosphere,float biomassKg,float green=0,
            float autoIce=0,float autoGrowth=0,int autoScience=0)
        {
            Melted=melted;
            Atmosphere=atmosphere;
            BiomassKg=biomassKg;
            Green=green;
            AutoIce=autoIce;
            AutoGrowth=autoGrowth;
            AutoScience=autoScience;
        }

        internal void Write(BinaryWriter w)
        {
            w.Write(Melted); w.Write(Atmosphere); w.Write(BiomassKg);
            w.Write(Green); w.Write(AutoIce); w.Write(AutoGrowth); w.Write(AutoScience);
        }

        internal static bool Read(BinaryReader r,out PlanetProgress result,bool legacy=false)
        {
            float melt=r.ReadSingle(), air=r.ReadSingle(), mass=r.ReadSingle();
            result=legacy ? new PlanetProgress(melt,air,mass) :
                new PlanetProgress(melt,air,mass,r.ReadSingle(),r.ReadSingle(),r.ReadSingle(),r.ReadInt32());
            return melt>=0 && melt<=1 && air>=0 && air<=100 && mass>=0 && mass<float.MaxValue &&
                result.Green>=0 && result.Green<=1 && result.AutoIce>=0 && result.AutoIce<float.MaxValue &&
                result.AutoGrowth>=0 && result.AutoGrowth<float.MaxValue && result.AutoScience>=0;
        }
    }

    // Only expose peers that have loaded this visit to the networked scene.
    // A snapshot sent before the guest has subscribed would otherwise be lost.
    internal sealed partial class ExpeditionLink : ISurfaceLink, IDisposable
    {
        private const byte State=80, Loaded=81, Return=82, Data=83, Board=84, Globe=85, Purchase=86,
            Ice=87, Landed=88;
        internal CrewResearch Lab { get; private set; }=new();
        internal ShiftStats Stats { get; private set; }=new();
        internal event Action Purchased;
        private readonly ISurfaceLink transport;
        private readonly HashSet<ulong> ready=new();
        private readonly HashSet<ulong> landed=new();
        private bool localLanded;
        internal uint Visit => visit;
        internal bool Running { get; private set; }
        internal int LandingCount => Leader ? landed.Count+(localLanded ? 1 : 0) : reportedVotes;
        internal event Action<uint,byte[]> IceReceived;
        private readonly HashSet<ulong> sentGlobe=new();
        internal byte[] GlobeMap { get; set; }
        private readonly HashSet<ulong> passengers=new();
        private Vector3 boardingPoint;
        internal bool Aboard { get; private set; }
        internal bool IsPassenger(ulong id) => passengers.Contains(id);
        internal int PassengerCount => passengers.Count;
        internal bool CanLaunch
        {
            get
            {
                if (!Leader || !arrived || Target!=Stage.Hub || !Aboard) return false;
                // Include newly connected players even before their first pose.
                foreach (ulong peer in transport.ConnectedPeers)
                    if (!passengers.Contains(peer)) return false;
                return true;
            }
        }
        // Loading a scene and agreeing to leave it are separate acknowledgements.
        private readonly HashSet<ulong> returnVotes=new();
        private int reportedVotes, reportedPlayers;
        internal bool ReturnRequested { get; private set; }
        internal int ReturnCount => Leader ? returnVotes.Count+(ReturnRequested ? 1 : 0) : reportedVotes;
        internal int PlayerCount => Leader ? transport.ConnectedPeers.Count+1 : reportedPlayers;
        private readonly Func<double> clock;
        private ulong lobby;
        private uint visit;
        private double deadline, nextStatus;
        private bool arrived;
        public ulong LobbyId => transport.LobbyId;
        public ulong LocalPeerId => transport.LocalPeerId;
        internal int? PeerPingMilliseconds(ulong peer) =>
            (transport as PlanetSteamSession)?.PeerPingMilliseconds(peer);
        public bool IsHost => transport.IsHost;
        public IReadOnlyCollection<ulong> ConnectedPeers => ready;
        public event Action<ulong,byte[]> Received;
        public event Action<ulong> PeerClosed;
        internal Stage Target { get; private set; }
        internal PlanetProgress Progress { get; set; }
        internal HubPurchase Purchases { get; private set; }
        internal bool Leader => LobbyId==0 || IsHost;
        private LandingSites sites;
        internal LandingSites Sites => sites??=LandingSites.For(PlanetLayout.Active);
        internal int OpenSites => Lab.Level(Research.Poles)>0 ? Sites.Count : Math.Min(Sites.BaseCount,1+Lab.Level(Research.Navigation));
        internal int LandingIndex => Lab.Destination<OpenSites ? Lab.Destination : 0;
        // Zero: no course plotted. 1..6: destination pending. 255: boost spent this shift.
        private byte course;
        internal bool Transferred => course==byte.MaxValue;
        internal int Course => Transferred ? -1 : course-1;
        internal const float TransferSeconds=2;
        internal bool CanPlot => Target==Stage.Planet && Running && !Transferred &&
            Lab.Level(Research.Transfer)>0 && OpenSites>CrewResearch.TransferNavigation;
        internal int Shift { get; private set; }
        internal int Duration { get; set; }=30;
        internal float Remaining => Target!=Stage.Planet ? 0 :
            Running ? (float)Math.Max(0,deadline-clock()) : Duration;

        internal ExpeditionLink(ISurfaceLink transport,Func<double> clock)
        {
            this.transport=transport;
            this.clock=clock;
            transport.Received+=Receive;
            transport.PeerClosed+=DropPeer;
        }

        private void DropPeer(ulong id)
        {
            ready.Remove(id);
            landed.Remove(id);
            passengers.Remove(id);
            sentGlobe.Remove(id);
            returnVotes.Remove(id);
            nextStatus=0;
            PeerClosed?.Invoke(id);
        }

        public void Dispose()
        {
            transport.Received-=Receive;
            transport.PeerClosed-=DropPeer;
        }

        internal void Go(Stage where)
        {
            if (!Leader && where!=Stage.Menu) return;
            if (where==Stage.Planet)
            {
                if (!CanLaunch) return;
                Shift++;
            }
            if (where==Stage.Menu) Shift=0;
            Change(where,visit+1);
            if (where==Stage.Planet)
            {
                Stats.Credit(LocalPeerId,0);
                foreach (ulong peer in transport.ConnectedPeers) Stats.Credit(peer,0);
            }
        }

        internal void Restore(WorldSave save)
        {
            if (!Leader || Target!=Stage.Hub || arrived) throw new InvalidOperationException();
            Shift=save.Shift;
            Duration=save.Duration;
            Lab=save.Lab;
            Progress=save.Progress;
            GlobeMap=save.Globe;
        }

        private void Change(Stage where,uint serial)
        {
            if (where!=Stage.Hub || Target!=Stage.End) GlobeMap=null;
            Target=where;
            Purchases=HubPurchase.None;
            Stats=new ShiftStats();
            sentGlobe.Clear();
            if (where==Stage.Menu)
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                TestEpoch=0;
#endif
                Progress=default;
                Lab=new CrewResearch();
            }
            visit=serial;
            ready.Clear();
            landed.Clear();
            localLanded=Running=false;
            course=0;
            passengers.Clear();
            Aboard=false;
            returnVotes.Clear();
            ReturnRequested=false;
            reportedVotes=reportedPlayers=0;
            arrived=false;
            nextStatus=0;
        }

        internal void Arrive()
        {
            if (arrived) return;
            arrived=true;
            nextStatus=0;
        }

        // Loaded means the receiver exists. Landed means the actual spawn
        // colliders are ready, including the last edits from the previous shift.
        internal void ConfirmLanding()
        {
            if (!arrived || Target!=Stage.Planet || localLanded) return;
            localLanded=true;
            PlayLog.Event($"landing ready shift={Shift}");
            nextStatus=0;
        }

        internal void ReturnToHub()
        {
            if (Target!=Stage.End || ReturnRequested) return;
            ReturnRequested=true;
            PlayLog.Event("return requested");
            nextStatus=0;
            if (Leader && PlayerCount==1) Go(Stage.Hub);
        }

        internal bool SetAboard(bool value,Vector3 position)
        {
            if (!arrived || Target!=Stage.Hub || Aboard==value) return false;
            if (value && !StationView.AtHatch(position)) return false;
            Aboard=value;
            PlayLog.Event("shuttle aboard="+value);
            boardingPoint=position;
            if (value) passengers.Add(LocalPeerId);
            else passengers.Remove(LocalPeerId);
            nextStatus=0;
            return true;
        }

        internal bool SelectLanding(int site)
        {
            if (!Leader || !arrived || Target!=Stage.Hub || !Aboard || site<0 || site>=OpenSites) return false;
            if (site==Lab.Destination) return true;
            Lab.Destination=(byte)site;
            nextStatus=0;
            Purchased?.Invoke(); // checkpoint the common flight plan with the ship's research
            return true;
        }

        internal bool PlotCourse(int site)
        {
            if (!Leader || !CanPlot || site< -1 || site>=OpenSites || site==LandingIndex) return false;
            course=(byte)(site+1);
            nextStatus=0;
            return true;
        }

        internal bool Transfer(int gathered)
        {
            if (!Leader || !CanPlot || Course<0 || Course>=OpenSites || !arrived ||
                gathered!=PlayerCount || Remaining<=TransferSeconds+1) return false;
            PlayLog.Event($"transfer shift={Shift} from={LandingIndex} to={Course} crew={gathered}");
            Lab.Destination=(byte)Course;
            course=byte.MaxValue;
            nextStatus=0;
            return true;
        }

        internal bool CanPurchase(Research item) =>
            item<=Research.Poles && (item!=Research.Navigation || OpenSites<Sites.BaseCount) &&
            (item!=Research.Transfer || Sites.BaseCount>CrewResearch.TransferNavigation) &&
            (item<Research.ThermalFleet || ClimatePlan.Lock(this,item).Length==0) &&
            (Progress.HasWater || item is not (Research.Scanner or Research.ScanRadius)) && Lab.CanBuy(item,Progress.BiomassKg);

        internal bool PurchaseAt(Research item,Vector3 position)
        {
            if (Target!=Stage.Hub || !arrived || Aboard || !StationView.AtTerminal(position) ||
                !CanPurchase(item)) return false;
            int level=Lab.Level(item);
            if (Leader) return PurchaseLevel(item,level);
            using var stream=new MemoryStream();
            using var writer=new BinaryWriter(stream);
            writer.Write((byte)item);
            writer.Write((byte)level);
            writer.Write(position.x);
            writer.Write(position.z);
            return transport.Send(Packet(Purchase,stream.ToArray()),true);
        }

        private bool PurchaseLevel(Research item,int expectedLevel)
        {
            if (!CanPurchase(item) || !Lab.Buy(item,expectedLevel,Progress.BiomassKg)) return false;
            Purchases|=item switch
            {
                Research.Scanner=>HubPurchase.Scanner,
                Research.Lance=>HubPurchase.Lance,
                Research.Water=>HubPurchase.Water,
                Research.Duo=>HubPurchase.Duo,
                _=>HubPurchase.Upgrade
            };
            if (item==Research.Duration) Duration+=CrewResearch.ExtraSeconds;
            PlayLog.Event($"upgrade={item} level={Lab.Level(item)} balance={Lab.Science}");
            Purchased?.Invoke();
            nextStatus=0;
            return true;
        }

        internal void ResolveShift(Planet surface,int players)
        {
            // Settle manual work first. Never pay a tool reward for drone work
            // or include it a second time in the next shift's starting volume.
            Lab.Settle(surface);
            Progress=surface.Ice.Volume.AdvanceClimate(this,players);
        }

        internal void Tick(Planet surface=null)
        {
            CheckLobby();
            if (!arrived || Target==Stage.Menu) return;
            if (Leader && Target==Stage.Planet && !Running)
            {
                if (landed.RemoveWhere(id=>!Connected(id))>0) nextStatus=0;
                if (localLanded && LandingCount==PlayerCount)
                {
                    deadline=clock()+Duration;
                    Running=true;
                    nextStatus=0;
                    PlayLog.Event($"shift start shift={Shift} crew={PlayerCount}");
                }
            }
            if (Leader && Target==Stage.Planet && Running && Remaining<=0)
            {
                if (surface!=null)
                {
                    ResolveShift(surface,PlayerCount);
                }
                Stats.Settle(Lab.BaseReward+Lab.BonusReward,Lab);
                Target=Stage.End;
                Running=false;
                nextStatus=0;
            }
            if (LobbyId==0) return;
            ready.RemoveWhere(id=>!Connected(id));
            if (sentGlobe.Count!=0) sentGlobe.RemoveWhere(id=>!ready.Contains(id));
            if (IsHost && Target==Stage.Hub && passengers.RemoveWhere(DepartedPassenger)>0) nextStatus=0;
            if (IsHost && Target==Stage.End)
            {
                if (returnVotes.RemoveWhere(id=>!Connected(id))>0) nextStatus=0;
                // Include peers still loading, and re-evaluate after a disconnect.
                if (ReturnRequested && ReturnCount==PlayerCount)
                {
                    Go(Stage.Hub);
                    transport.Send(Packet(State),true);
                    return;
                }
            }
            if (clock()<nextStatus) return;
            nextStatus=clock()+.5;
            if (IsHost) transport.Send(Packet(State),true);
            else transport.Send(Packet(Aboard ? Board : ReturnRequested ? Return :
                Target==Stage.Planet && localLanded ? Landed : Loaded),true);
        }

        private bool DepartedPassenger(ulong id) => id!=LocalPeerId && !Connected(id);

        // Send the static map once per visit, including late arrivals. A failed
        // enqueue will be retried on the next loaded/boarding heartbeat.
        private void PeerArrived(ulong sender)
        {
            if (ready.Add(sender) && Target==Stage.Planet) Stats.Credit(sender,0);
            if (Target==Stage.Hub && GlobeMap!=null && !sentGlobe.Contains(sender) &&
                transport.SendTo(sender,Packet(Globe,GlobeMap),true)) sentGlobe.Add(sender);
        }

        private void CheckLobby()
        {
            if (lobby==LobbyId) return;
            lobby=LobbyId;
            ready.Clear();
            if (lobby!=0 && IsHost)
            {
                if (Target==Stage.Menu) Go(Stage.Hub);
                nextStatus=0;
            }
            else
            {
                Change(Stage.Menu,0);
                Shift=0;
            }
        }

        internal bool Connected(ulong id)
        {
            foreach (ulong peer in transport.ConnectedPeers) if (peer==id) return true;
            return false;
        }

        private byte[] Packet(byte type,byte[] content=null)
        {
            using var stream=new MemoryStream();
            using var w=new BinaryWriter(stream);
            w.Write(type);
            w.Write(visit);
            if (type==State)
            {
                w.Write((byte)Target);
                w.Write(Shift);
                w.Write(Remaining);
                w.Write(Duration);
                w.Write((byte)(Target==Stage.Planet ? LandingCount : ReturnCount));
                w.Write((byte)PlayerCount);
                if (Target==Stage.Planet) { w.Write(Running); w.Write(course); }
                if (Target==Stage.Hub) w.Write((byte)Purchases);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                Lab.Tuning.Write(w,TestEpoch);
#endif
                Lab.Write(w,Target==Stage.End);
                if (Target is Stage.Planet or Stage.End) Stats.Write(w);
                if (Target!=Stage.Menu) Progress.Write(w);
                foreach (ulong id in passengers) w.Write(id);
            }
            if (type==Board)
            {
                w.Write(boardingPoint.x);
                w.Write(boardingPoint.z);
            }
            // Unreliable poses can trail a reliable relocation. Ice, progress and
            // purchase messages remain visit-wide and must never be dropped here.
            if (type==Data && Target==Stage.Planet) w.Write(Lab.Destination);
            if (content!=null) w.Write(content);
            return stream.ToArray();
        }

        private void Receive(ulong sender,byte[] packet)
        {
            if (packet.Length<5 || LobbyId==0 || !Connected(sender)) return;
            CheckLobby();
            using var r=new BinaryReader(new MemoryStream(packet,false));
            byte type=r.ReadByte();
            uint serial=r.ReadUInt32();
            if (type==State && !IsHost && serial>=visit && packet.Length>=20)
            {
                var stage=(Stage)r.ReadByte();
                int shift=r.ReadInt32();
                float time=r.ReadSingle();
                int duration=r.ReadInt32();
                int votes=r.ReadByte(),players=r.ReadByte();
                int passengerBytes=packet.Length-20-CrewResearch.Bytes(stage==Stage.End);
                bool running=false;
                byte route=0;
                if (stage==Stage.Planet)
                {
                    if (passengerBytes<2) return;
                    passengerBytes-=2;
                    running=r.ReadBoolean();
                    route=r.ReadByte();
                    if (route!=byte.MaxValue && route>LandingSites.MaxSites) return;
                }
                var purchases=HubPurchase.None;
                if (stage!=Stage.Menu) passengerBytes-=PlanetProgress.Bytes;
                if (stage==Stage.Hub)
                {
                    passengerBytes--;
                    if (passengerBytes<0) return;
                    purchases=(HubPurchase)r.ReadByte();
                    if ((purchases&~(HubPurchase.Upgrade|HubPurchase.Lance|HubPurchase.Scanner|
                        HubPurchase.Water|HubPurchase.Duo))!=0) return;
                }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                passengerBytes-=DeveloperBalance.Bytes;
                if (passengerBytes<0) return;
                var tuning=DeveloperBalance.Read(r,out uint epoch);
                if (tuning==null || epoch>serial) return;
#endif
                int rows=0;
                if (stage is Stage.Planet or Stage.End)
                {
                    if (passengerBytes<=0 || passengerBytes%ShiftStats.RowBytes!=0) return;
                    rows=passengerBytes/ShiftStats.RowBytes;
                    passengerBytes=0;
                }
                if (stage<Stage.Hub || stage>Stage.End || shift<0 || duration<1 || duration>86400 ||
                    players<1 || players>PlanetSteamSession.PlayerLimit || votes>players ||
                    passengerBytes<0 || passengerBytes%8!=0 || passengerBytes>players*8 ||
                    (stage!=Stage.Hub && passengerBytes!=0) || !(time>=0 && time<=duration)) return;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                var previousTuning=Lab.Tuning;
                Lab.SetTuning(tuning);
                if (!Lab.Read(r,stage==Stage.End))
                {
                    Lab.SetTuning(previousTuning);
                    return;
                }
#else
                if (!Lab.Read(r,stage==Stage.End)) return;
#endif
                if (route!=0 && (!running || Lab.Level(Research.Transfer)==0 ||
                    route!=byte.MaxValue && (route>OpenSites || route==LandingIndex+1))) return;
                ShiftStats stats=null;
                if (rows>0)
                {
                    stats=ShiftStats.Read(r,rows,stage==Stage.End ? Lab.BaseReward+Lab.BonusReward : 0);
                    if (stats==null) return;
                }
                var progress=Progress;
                if (stage!=Stage.Menu && !PlanetProgress.Read(r,out progress)) return;
                if (serial!=visit) Change(stage,serial);
                else Target=stage;
                if (stats!=null) Stats=stats;
                Progress=progress;
                Purchases=purchases;
                Shift=shift;
                Duration=duration;
                reportedVotes=votes;
                reportedPlayers=players;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                TestEpoch=epoch;
#endif
                Running=running;
                course=route;
                passengers.Clear();
                for (int i=0;i<passengerBytes;i+=8)
                {
                    ulong id=r.ReadUInt64();
                    if (id!=LocalPeerId) passengers.Add(id);
                }
                // Don't undo a local boarding/exiting action with an in-flight status.
                if (Aboard) passengers.Add(LocalPeerId);
                deadline=clock()+time;
                ready.Add(sender);
                return;
            }
            // A reliable stream spans the hub and all its shifts. Don't lose
            // ice queued just before a visit change. Poses stay visit-scoped.
            if (type==Ice && !IsHost && Target!=Stage.Menu && serial<=visit && packet.Length>5)
            {
                IceReceived?.Invoke(serial,r.ReadBytes(packet.Length-5));
                return;
            }
            if (!arrived || serial!=visit) return;
            if (type==Purchase && IsHost && Target==Stage.Hub && packet.Length==15 &&
                ready.Contains(sender) && !IsPassenger(sender))
            {
                var item=(Research)r.ReadByte();
                int level=r.ReadByte();
                var position=new Vector3(r.ReadSingle(),StationView.EyeHeight,r.ReadSingle());
                if (StationView.AtTerminal(position)) PurchaseLevel(item,level);
            }
            else if (type==Globe && !IsHost && Target==Stage.Hub && GlobeMap==null &&
                OrbitalMelt.Valid(packet,5))
            {
                GlobeMap=r.ReadBytes(packet.Length-5);
            }
            else if (type==Board && IsHost && Target==Stage.Hub && packet.Length==13)
            {
                Vector3 point=new(r.ReadSingle(),1.53f,r.ReadSingle());
                if (!StationView.AtHatch(point)) return;
                PeerArrived(sender);
                if (passengers.Add(sender)) nextStatus=0;
            }
            else if ((type==Loaded || type==Return || type==Landed) && IsHost && packet.Length==5)
            {
                PeerArrived(sender);
                if (type==Landed && Target==Stage.Planet && landed.Add(sender)) nextStatus=0;
                if (type==Loaded && Target==Stage.Hub && passengers.Remove(sender)) nextStatus=0;
                if (type==Return && Target==Stage.End && returnVotes.Add(sender)) nextStatus=0;
            }
            else if (type==Data && ready.Contains(sender) && packet.Length>5)
            {
                if (Target==Stage.Planet && (packet.Length<7 || r.ReadByte()!=Lab.Destination)) return;
                Received?.Invoke(sender,r.ReadBytes(packet.Length-(int)r.BaseStream.Position));
            }
        }

        internal bool CanStreamIce(ulong peer) =>
            transport is not PlanetSteamSession steam || steam.CanStreamIce(peer);

        internal bool SendIce(ulong peer,byte[] packet) =>
            IsHost && arrived && ready.Contains(peer) && transport.SendTo(peer,Packet(Ice,packet),true);

        public bool Send(byte[] packet,bool reliable) =>
            arrived && ready.Count>0 && transport.Send(Packet(Data,packet),reliable);

        public bool SendTo(ulong peer,byte[] packet,bool reliable) =>
            arrived && ready.Contains(peer) && transport.SendTo(peer,Packet(Data,packet),reliable);
    }
}
