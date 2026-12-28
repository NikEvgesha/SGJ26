using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    internal interface ISurfaceLink
    {
        ulong LobbyId { get; }
        ulong LocalPeerId { get; }
        bool IsHost { get; }
        IReadOnlyCollection<ulong> ConnectedPeers { get; }
        event Action<ulong, byte[]> Received;
        event Action<ulong> PeerClosed;
        bool Send(byte[] packet, bool reliable);
        bool SendTo(ulong peer, byte[] packet, bool reliable);
    }

    internal struct SurfacePose
    {
        internal SuitStyle style;
        public Vector3 up, look;
        public bool firing;
        internal FieldTool tool;
        internal bool watering, usingBall; // Ball ownership is replicated separately.
        internal int rank; // Derived from the shared lab. Never trusted from a peer.
        public float received, height, crouch;
        public Vector3 Eye => up * (height + PlanetIce.EyeHeight - PlanetIce.CrouchDrop*crouch);
    }

    // Only the host raycasts and integrates heat. A guest reports its pose and trigger,
    // never a target tile, a duration, or a science award.
    internal sealed class SurfaceNetwork : IDisposable
    {
        private enum Kind : byte { Snapshot, Snow, Input, Crew, Packed, BallAction, BallDenied }
        private readonly ExpeditionLink link;
        private readonly Planet planet;
        private readonly HashSet<int> changed = new();
        private readonly HashSet<int> watered=new();
        private readonly HashSet<int> moved=new();
        private int rollPhase;
        private float nextCheck,ballMessageUntil;
        private readonly HashSet<int> ballUpdates=new();
        private readonly Dictionary<ulong,float> nextAction=new();
        internal IceVolume.Snowball LocalBall => planet.Ice.Volume.ControlledBall(link.LocalPeerId);
        internal string BallHint(SurfacePose pose)
        {
            var ball=LocalBall;
            if (Time.unscaledTime<ballMessageUntil)
                return ball==null && planet.Ice.Volume.BallLimitReached
                    ? "Достигнут лимит шаров   ·   Подберите готовый шар"
                    : "Проверьте расстояние до шара и свободное место";
            if (ball==null || ball.mode==IceVolume.BallMode.Carry)
                return planet.Ice.Volume.StackHint(pose,ball!=null);
            return ball.radius>=IceVolume.MaxBallRadius
                ? "Шар готов    ·    V  поднять    ·    B  отпустить"
                : "WASD  катить    ·    V  поднять    ·    B  отпустить";
        }

        internal void BallAction(SurfacePose pose,bool lift)
        {
            if (link.Leader) Act(link.LocalPeerId,pose,lift);
            else
            {
                int top=lift && LocalBall?.mode!=IceVolume.BallMode.Roll ? planet.Ice.Volume.AimedTop(pose) : -1;
                link.Send(new byte[]{(byte)Kind.BallAction,(byte)(lift?1:0),(byte)(top+1)},true);
            }
        }

        private void Act(ulong player,SurfacePose pose,bool lift,int? expectedTop=null)
        {
            float now=Time.unscaledTime;
            if (nextAction.TryGetValue(player,out float next) && now<next) return;
            nextAction[player]=now+.12f;
            bool ok=planet.Ice.Volume.HandleBall(player,pose,lift,ballUpdates,expectedTop);
            if (player==link.LocalPeerId) ballMessageUntil=ok ? 0 : now+1.6f;
            else if (!ok) link.SendTo(player,new byte[]{(byte)Kind.BallDenied},true);
        }

        private bool sentFire, sentWater;
        private FieldTool sentTool;
        private const int BatchSize=8, MaxStrokes=128, MaxBlocksPerStroke=128;
        private readonly List<IceVolume.Stroke> cuts=new();
        private readonly Queue<(uint visit,byte[] packet)> received=new();
        private uint? syncedVisit, completedVisit;
        private readonly IceVolume source;
        private readonly Camera view;
        private const int PoseBytes=7*sizeof(float)+2;
        private readonly MemoryStream output=new(6+(8+PoseBytes+SuitStyle.Bytes)*PlanetSteamSession.PlayerLimit);
        private readonly BinaryWriter poseWriter;
        private readonly Dictionary<ulong,SurfacePose> staged=new();
        internal sealed class Outbox
        {
            public bool first=true;
            public uint? syncedVisit;
            public readonly Queue<int> queue=new();
            public readonly HashSet<int> pending=new();
            public readonly List<IceVolume.Stroke> cuts=new();
            private uint? visit;
            private int remaining;

            // A late arrival must receive the complete initial world. Fresh
            // edits to already sent blocks join the FIFO behind that snapshot
            // and must not prolong the landing while the crew keeps watering.
            public void BeginVisit(uint serial)
            {
                if (visit==serial) return;
                visit=serial;
                remaining=queue.Count;
            }

            public bool CoversLanding(int count) => count>=remaining;

            // Advance only after the reliable transport accepted the packet.
            public void Sent(int count)
            {
                first=false;
                cuts.Clear();
                for (int i=0;i<count;i++) pending.Remove(queue.Dequeue());
                remaining=Math.Max(0,remaining-count);
                if (remaining==0) syncedVisit=visit;
            }

            public void Append(List<IceVolume.Stroke> batch)
            {
                foreach (var cut in batch)
                {
                    if (first || cut.Blocks.Length>MaxBlocksPerStroke) Include(cut.Blocks);
                    else cuts.Add(cut);
                }
                // A slow connection cannot retain unbounded command history.
                if (cuts.Count<=MaxStrokes) return;
                foreach (var cut in cuts) Include(cut.Blocks);
                cuts.Clear();
            }

            public void Include(IEnumerable<int> ids)
            {
                foreach (int i in ids) if (pending.Add(i)) queue.Enqueue(i);
            }
        }
        private readonly Dictionary<ulong,Outbox> peers=new();
        private Vector3 landing;
        private bool hasSnapshot;
        private float heatTime;
        private readonly List<ulong> expired = new();
        internal readonly Dictionary<ulong,SurfacePose> Others = new();
        private float nextSend;
        private float nextSummary;
        private int snowBytes,iceWaits,updates,peakQueue,rejected;
        private double peakWork;
        private ulong room;
        private uint sequence, lastCrew;
        private readonly Dictionary<ulong,uint> lastInput = new();
        internal bool Ready => link.Leader || syncedVisit==link.Visit;
        internal bool Relocating { get; private set; }
        private SurfacePose hostPose;
        private bool joiningShift;
        internal bool CrewReady => link.Leader || lastCrew!=0;
        internal event Action<Vector3,SurfacePose?> Land;

        internal SurfaceNetwork(Planet planet, ExpeditionLink link)
        {
            this.planet=planet;
            this.link=link;
            poseWriter=new BinaryWriter(output);
            link.Received+=Receive;
            link.IceReceived+=ReceiveIce;
            link.PeerClosed+=DropPeer;
            source=planet.Ice.Volume;
            view=planet.GetComponent<SurfaceSession>()?.View;
            if (link.IsHost && link.LobbyId!=0) source.Carved+=cuts.Add;
            source.ClimateChanged+=SendClimate;
            CheckRoom();
        }

        private void SendClimate()
        {
            int[] snapshot={IceVolume.ClimateRecord};
            foreach(var peer in peers.Values) peer.Include(snapshot);
        }

        public void Dispose()
        {
            link.Received-=Receive;
            link.IceReceived-=ReceiveIce;
            link.PeerClosed-=DropPeer;
            source.Carved-=cuts.Add;
            source.ClimateChanged-=SendClimate;
            poseWriter.Dispose();
        }

        // A reconnect can complete during take-off, when Step is suspended.
        // Its new client needs a Snapshot, even if its Steam ID has not changed.
        private void DropPeer(ulong id)
        {
            if (link.Leader) planet.Ice.Volume.ReleaseBalls(id,ballUpdates);
            nextAction.Remove(id);
            Others.Remove(id);
            peers.Remove(id);
            lastInput.Remove(id);
        }

        internal void CheckRoom()
        {
            if (room==link.LobbyId) return;
            room=link.LobbyId;
            peers.Clear();
            hasSnapshot=false;
            syncedVisit=completedVisit=null;
            received.Clear();
            cuts.Clear();
            ResetPlayers();
        }

        private void ResetBalls()
        {
            nextAction.Clear();
            rollPhase=0;
            ballMessageUntil=0;
            if (link.Leader) planet.Ice.Volume.ReleaseBalls(null,ballUpdates);
        }

        internal void ResetPlayers()
        {
            ResetBalls();
            // Repeat visits receive a Snow fence without a spawn header. The
            // previous shift's scene can still be visible when the plan arrives.
            landing=link.Target==Stage.Planet ? planet.Sites.Normal(link.LandingIndex) : planet.Landing;
            Relocating=false;
            heatTime=0;
            sentFire=false;
            nextSend=0;
            changed.Clear();
            moved.Clear();
            watered.Clear();
            nextCheck=0;
            Others.Clear();
            lastInput.Clear();
            sequence=lastCrew=0;
            hostPose=default;
            joiningShift=false;
        }

        internal void Relocate()
        {
            ResetBalls();
            landing=planet.Landing;
            Relocating=!link.Leader;
            lastCrew=0;
            hostPose=default;
            joiningShift=false;
            // A new origin for movement validation, not a new ice snapshot or shift.
            // ExpeditionLink filters delayed pose packets from the old site.
            Others.Clear();
            nextSend=0;
            heatTime=0;
        }

        internal void Step(SurfacePose local, float dt)
        {
            CheckRoom();
            if (Time.unscaledTime>=nextSummary)
            {
                nextSummary=Time.unscaledTime+5;
                PlayLog.Event($"surface ready={Ready} tool={local.tool} water={local.watering} height={local.height:0.00} ice={planet.Ice.Volume.Removed:0.00} updates={updates} bytes={snowBytes} waits={iceWaits} queue={peakQueue} rejected={rejected} peakMs={peakWork*1000:0.0}");
                snowBytes=iceWaits=updates=peakQueue=rejected=0;
                peakWork=0;
            }
            double started=Time.realtimeSinceStartupAsDouble;
            bool wasReady=Ready;
            if (room!=0 && !link.IsHost) ApplySnow(local.Eye);
            peakWork=Math.Max(peakWork,Time.realtimeSinceStartupAsDouble-started);
            // Land can reposition a late joiner. Send its new pose next frame.
            if (!wasReady || !Ready) return;
            float now=Time.unscaledTime;
            bool playing=link.Target==Stage.Planet && link.Running;
            if (room==0 || link.IsHost)
            {
                expired.Clear();
                foreach (ulong id in peers.Keys)
                    if (!link.Connected(id)) expired.Add(id);
                foreach (ulong id in expired) DropPeer(id);
                if (playing) heatTime+=dt;
                if (playing && heatTime>=1f/30)
                {
                    planet.Ice.Volume.AdvanceBalls(link.LocalPeerId,local,Others,ballUpdates,rollPhase);
                    rollPhase=(rollPhase+1)%IceVolume.RollPhases;
                    if (local.firing) UseTool(link.LocalPeerId,local,heatTime);
                    foreach (var pair in Others)
                        if (pair.Value.firing && now-pair.Value.received<.24f) UseTool(pair.Key,pair.Value,heatTime);
                    if (watered.Count>0)
                    {
                        foreach (var peer in peers.Values) peer.Include(watered);
                        watered.Clear();
                    }
                    if (now>=nextCheck)
                    {
                        nextCheck=now+.10f;
                        planet.Ice.Volume.Settle(local,Others,moved);
                        if (moved.Count>0)
                        {
                            PlayLog.Event($"ice settled blocks={moved.Count}");
                            foreach (var peer in peers.Values) peer.Include(moved);
                            moved.Clear();
                        }
                    }
                    planet.Ice.Volume.Flush();
                    planet.Ice.Volume.SettleBalls(ballUpdates);
                    peakWork=Math.Max(peakWork,Time.realtimeSinceStartupAsDouble-started);
                    heatTime=0;
                }
                if (ballUpdates.Count!=0)
                {
                    foreach (var peer in peers.Values) peer.Include(ballUpdates);
                    ballUpdates.Clear();
                }
                if (room==0) { changed.Clear(); return; }
            }
            if (playing && now<nextSend && (link.IsHost ||
                sentFire==local.firing && sentTool==local.tool && sentWater==local.watering)) return;
            nextSend=now+.05f;
            if (!link.IsHost)
            {
                if (!playing) return;
                sentFire=local.firing;
                sentTool=local.tool;
                sentWater=local.watering;
                link.Send(Poses(local),false);
                return;
            }
            byte[] broadcast=null,crewFrame=null;
            // Preserve any pending final changes even if the player is still
            // acknowledging the next visit. Send the baseline once per connection.
            if (cuts.Count>0)
                foreach (var peer in peers.Values) peer.Append(cuts);
            foreach (ulong id in link.ConnectedPeers)
            {
                if (!peers.TryGetValue(id,out var peer))
                {
                    peers[id]=peer=new Outbox();
                    peer.Include(planet.Ice.Volume.Modified);
                }
                bool joining=playing && peer.syncedVisit!=link.Visit;
                // An empty last batch is a reliable fence for this landing.
                if (peer.syncedVisit!=link.Visit || peer.queue.Count>0 || peer.cuts.Count>0)
                    SendSnow(id,peer,local,ref broadcast);
                // One reliable frame at the fence. The regular broadcast shares its
                // sequence, so a delayed copy cannot rewind the crew.
                if (joining && peer.syncedVisit==link.Visit)
                    link.SendTo(id,crewFrame??=Poses(local),true);
            }
            changed.Clear();
            cuts.Clear();
            if (playing && peers.Count>0) link.Send(crewFrame??Poses(local),false);
        }

        private bool Connected(ulong id)
        {
            foreach (var peer in link.ConnectedPeers) if (peer==id) return true;
            return false;
        }

        private void UseTool(ulong player,SurfacePose pose,float dt)
        {
            var ice=planet.Ice;
            if (!link.Lab.HasTool(pose.tool) || ice.Volume.ControlledBall(player)!=null) return;
            var tool=link.Lab.Tool(pose.tool,pose.watering);
            if (pose.watering)
            {
                if (ice.AimWater(pose.Eye,pose.look,out var wet,out bool fertile,tool) && fertile)
                {
                    float kg=ice.Irrigate(wet,dt,watered,tool);
                    if (kg>0) link.Stats.CreditGrowth(player,kg);
                }
                return;
            }
            if (ice.Aim(pose.Eye,pose.look,out var hit,out bool allowed,tool.Reach) && allowed)
                link.Stats.Credit(player,ice.Thaw(hit,pose.look,dt,changed,tool));
        }

        // Initial sync and repair packets carry complete blocks. Live packets carry
        // only host-approved cuts. A block awaiting its baseline already includes
        // every cut up to the tick it is sent, so skip those IDs in the replay.
        private void SendSnow(ulong id,Outbox peer,SurfacePose host,ref byte[] broadcast)
        {
            peer.BeginVisit(link.Visit);
            peakQueue=Math.Max(peakQueue,peer.queue.Count+peer.cuts.Count);
            if (!link.CanStreamIce(id)) { iceWaits++; return; }
            bool shared=!peer.first && peer.queue.Count==0 && peer.cuts.Count==cuts.Count;
            if (shared && broadcast!=null)
            {
                if (link.SendIce(id,broadcast)) { peer.Sent(0); snowBytes+=broadcast.Length; updates++; }
                else iceWaits++;
                return;
            }
            using var stream=new MemoryStream(1024);
            using var w=new BinaryWriter(stream);
            w.Write((byte)(peer.first ? Kind.Snapshot : Kind.Snow));
            if (peer.first)
            {
                w.Write(planet.WorldSeed);
                w.Write(planet.MountainSeed);
                Write(w,link.Running ? host.up : planet.Landing);
            }
            w.Write(planet.Ice.Volume.Removed);
            w.Write((ushort)peer.cuts.Count);
            foreach (var cut in peer.cuts)
            {
                Write(w,cut.Point);
                w.Write(cut.Radius);
                w.Write(cut.Heat);
                if (cut.Heat==0) Write(w,cut.End);
                int count=cut.Blocks.Length;
                if (peer.pending.Count!=0)
                    foreach (int block in cut.Blocks) if (peer.pending.Contains(block)) count--;
                w.Write((ushort)count);
                foreach (int block in cut.Blocks)
                    if (!peer.pending.Contains(block)) w.Write((ushort)block);
            }
            long header=stream.Position;
            w.Write(false);
            w.Write((byte)0);
            int sent=0;
            foreach (int index in peer.queue)
            {
                planet.Ice.Volume.WriteBlock(w,index,true);
                if (++sent==BatchSize || stream.Length>=8192) break;
            }
            stream.Position=header;
            w.Write(peer.CoversLanding(sent));
            w.Write((byte)sent);
            // Only compress full blocks. Leave latency-sensitive strokes alone.
            byte[] payload=sent>0 && stream.Length>=512 ? Pack(stream) : stream.ToArray();
            if (shared) broadcast=payload;
            if (!link.SendIce(id,payload)) { iceWaits++; return; }
            snowBytes+=payload.Length;
            updates++;
            peer.Sent(sent);
        }

        private static byte[] Pack(MemoryStream raw)
        {
            using var packed=new MemoryStream();
            packed.WriteByte((byte)Kind.Packed);
            using (var zip=new DeflateStream(packed,System.IO.Compression.CompressionLevel.Fastest,true))
                raw.WriteTo(zip);
            return packed.Length<raw.Length ? packed.ToArray() : raw.ToArray();
        }

        private static Stream OpenIce(byte[] packet)
        {
            if (packet[0]!=(byte)Kind.Packed) return new MemoryStream(packet,false);
            // Stream into the existing bounded stroke/block reader. Never allocate
            // based on an untrusted decompressed length.
            var raw=new MemoryStream(packet,1,packet.Length-1,false);
            return new BufferedStream(new DeflateStream(raw,CompressionMode.Decompress));
        }

        private byte[] Poses(SurfacePose pose)
        {
            output.SetLength(0);
            pose.style=SuitStyle.Current;
            WritePoses(poseWriter,++sequence,link.LocalPeerId,pose,link.IsHost ? Others : null);
            return output.ToArray();
        }

        internal static void WritePoses(BinaryWriter w,uint seq,ulong local,SurfacePose pose,
            Dictionary<ulong,SurfacePose> others)
        {
            w.Write((byte)(others!=null ? Kind.Crew : Kind.Input));
            w.Write(seq);
            if (others!=null)
            {
                w.Write((byte)(others.Count+1));
                w.Write(local);
            }
            WritePose(w,pose);
            if (others!=null)
                foreach (var pair in others)
                {
                    w.Write(pair.Key);
                    var other=pair.Value;
                    if (Time.unscaledTime-other.received>=.24f) other.firing=false;
                    WritePose(w,other);
                }
        }

        private static void Write(BinaryWriter w,Vector3 v)
        {
            w.Write(v.x); w.Write(v.y); w.Write(v.z);
        }

        private static void WritePose(BinaryWriter w,SurfacePose pose)
        {
            Write(w,pose.up);
            Write(w,pose.look);
            w.Write(pose.height);
            w.Write((byte)((pose.firing ? 1 : 0) | ((int)pose.tool<<1) | (pose.tool==FieldTool.Duo && pose.watering ? 8 : 0)));
            w.Write((byte)Mathf.RoundToInt(pose.crouch*255));
            pose.style.Write(w);
        }

        private static Vector3 Direction(BinaryReader r)
        {
            Vector3 v=new(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
            if (!(Mathf.Abs(v.sqrMagnitude-1)<.01f)) throw new InvalidDataException();
            return v.normalized;
        }

        private static SurfacePose ReadPose(BinaryReader r,float radius,CrewResearch lab)
        {
            var pose=new SurfacePose
            {
                up=Direction(r), look=Direction(r), height=r.ReadSingle(), received=Time.unscaledTime
            };
            byte flags=r.ReadByte();
            pose.tool=(FieldTool)((flags>>1)&3);
            if (flags>15 || !lab.HasTool(pose.tool) || (flags&8)!=0 && pose.tool!=FieldTool.Duo)
                throw new InvalidDataException();
            pose.watering=pose.tool==FieldTool.Water || (flags&8)!=0;
            pose.rank=lab.Rank(pose.tool);
            pose.firing=(flags&1)!=0;
            pose.crouch=r.ReadByte()/255f;
            pose.style=SuitStyle.Read(r);
            if (!(pose.height>radius*.8f && pose.height<radius*1.5f))
                throw new InvalidDataException();
            return pose;
        }

        private void ReceiveIce(uint visit,byte[] packet)
        {
            if (packet.Length==0) return;
            CheckRoom();
            received.Enqueue((visit,packet));
            snowBytes+=packet.Length;
            updates++;
            peakQueue=Math.Max(peakQueue,received.Count);
        }

        private void Receive(ulong sender,byte[] packet)
        {
            CheckRoom();
            if (room==0 || !link.Running || !Connected(sender)) return;
            if (link.IsHost && (!peers.TryGetValue(sender,out var peer) || peer.syncedVisit!=link.Visit)) return;
            if (link.IsHost && packet.Length==3 && packet[0]==(byte)Kind.BallAction && packet[1]<=1 && packet[2]<=IceVolume.BallLimit)
            {
                if (Others.TryGetValue(sender,out var player) && Time.unscaledTime-player.received<.35f)
                    Act(sender,player,packet[1]==1,packet[2]-1);
                return;
            }
            if (!link.IsHost && packet.Length==1 && packet[0]==(byte)Kind.BallDenied)
            {
                ballMessageUntil=Time.unscaledTime+1.6f;
                return;
            }
            // Keep only the newest complete crew frame while rebuilding the ice.
            lastInput.TryGetValue(sender,out var previous);
            if (!TryReadPoses(packet,sender,link.IsHost,link.IsHost ? previous : lastCrew,
                planet.Radius,link.Lab,staged,out uint seq)) return;
            if (link.IsHost)
            {
                var pose=staged[sender];
                if (Mathf.Abs(Vector3.Dot(pose.up,pose.look))>.9995f) return;
                if (Others.TryGetValue(sender,out var prev))
                {
                    float maxDistance=.35f+4f*link.Lab.SprintFactor*(Time.unscaledTime-prev.received);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                    maxDistance*=Mathf.Max(1,link.Lab.Tuning.Factor(DeveloperBalance.Speed));
#endif
                    if (Vector3.Distance(prev.up,pose.up)*planet.Radius>maxDistance) { rejected++; return; }
                }
                lastInput[sender]=seq;
                Others[sender]=pose;
                return;
            }
            hostPose=staged[sender];
            lastCrew=seq;
            Others.Clear();
            foreach (var row in staged) if (row.Key!=link.LocalPeerId) Others[row.Key]=row.Value;
        }

        internal static bool TryReadPoses(byte[] packet,ulong sender,bool host,uint last,float radius,
            CrewResearch lab,Dictionary<ulong,SurfacePose> incoming,out uint seq)
        {
            seq=0;
            int header=host?5:6, row=PoseBytes+(host?0:sizeof(ulong));
            if (packet.Length<header || packet[0]!=(byte)(host?Kind.Input:Kind.Crew)) return false;
            int count=host ? 1 : packet[5];
            if (count<1 || count>PlanetSteamSession.PlayerLimit ||
                packet.Length<header+count*(row+SuitStyle.MinBytes) ||
                packet.Length>header+count*(row+SuitStyle.Bytes)) return false;
            try
            {
                using var r=new BinaryReader(new MemoryStream(packet,false));
                r.ReadByte();
                seq=r.ReadUInt32();
                if (seq<=last) return false;
                if (!host) r.ReadByte();
                incoming.Clear();
                for (int i=0;i<count;i++)
                {
                    ulong id=host ? sender : r.ReadUInt64();
                    if (id==0 || i==0 && id!=sender || incoming.ContainsKey(id)) return false;
                    incoming[id]=ReadPose(r,radius,lab);
                }
                return r.BaseStream.Position==packet.Length;
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException) { return false; }
        }

        // Steam can deliver an entire burst in one Update. Fold nearby changes
        // together before cooking colliders, and share the work across frames.
        private void ApplySnow(Vector3 eye)
        {
            var volume=planet.Ice.Volume;
            double start=Time.realtimeSinceStartupAsDouble;
            bool applied=false;
            bool hub=link.Target==Stage.Hub;
            if (hub && Ready && received.Count==0) return;
            // Finish the snapshot's collision and foliage work before adding
            // live edits. At low frame rates those could otherwise keep the
            // mesh queues nonempty forever and prevent landing.
            while (received.Count>0 && (Ready || completedVisit!=link.Visit))
            {
                var (visit,packet)=received.Dequeue();
                try
                {
                    using var r=new BinaryReader(OpenIce(packet));
                    Kind kind=(Kind)r.ReadByte();
                    if (kind==Kind.Snapshot)
                    {
                        int seed=r.ReadInt32(), mountains=r.ReadInt32();
                        var spawn=Direction(r);
                        if (visit==link.Visit)
                        {
                            landing=spawn;
                            joiningShift=link.Target==Stage.Planet && link.Running;
                        }
                        planet.LoadSurface(seed,mountains);
                        volume=planet.Ice.Volume;
                        volume.ResetIrrigation();
                        volume.OpenLatitudes(link.Lab.Level(Research.Poles)>0);
                        hasSnapshot=true;
                    }
                    if (!hasSnapshot || kind is not (Kind.Snapshot or Kind.Snow)) continue;
                    double removed=r.ReadDouble();
                    int strokes=r.ReadUInt16();
                    if (strokes>MaxStrokes || !(removed>=0 && removed<double.MaxValue))
                        throw new InvalidDataException();
                    for (int i=0;i<strokes;i++)
                    {
                        Vector3 point=new(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                        float radius=r.ReadSingle();
                        int heat=r.ReadInt32();
                        Vector3 end=heat==0 ? new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle()) : default;
                        int count=r.ReadUInt16();
                        if (!(radius>0 && radius<=4 && point.sqrMagnitude<1000000) || heat<0 || count>MaxBlocksPerStroke ||
                            heat==0 && (!(radius<=IceVolume.MaxBallRadius) || !((end-point).sqrMagnitude<=2.25f)))
                            throw new InvalidDataException();
                        for (int j=0;j<count;j++) volume.Replay(r.ReadUInt16(),point,radius,heat,end);
                    }
                    bool last=r.ReadBoolean();
                    int blocks=r.ReadByte();
                    if (blocks>BatchSize) throw new InvalidDataException();
                    for (int i=0;i<blocks;i++) volume.ReadBlock(r);
                    volume.Removed=removed;
                    applied=true;
                    if (last && !Ready && visit==link.Visit)
                    {
                        completedVisit=visit;
                        break;
                    }
                }
                catch (Exception ex) when (ex is IOException || ex is InvalidDataException)
                {
                    Debug.LogWarning("Ignored incomplete ice update.");
                }
                if (Time.realtimeSinceStartupAsDouble-start>=.0015) break;
            }
            if (applied) planet.SetEquatorMelt(volume.MeltFraction);
            bool liveJoin=joiningShift && !Ready && link.Running && link.Target==Stage.Planet;
            if (!Ready || hub) eye=liveJoin && CrewReady ? hostPose.Eye : landing*(planet.Radius+volume.Thickness);
            if (!volume.FlushNearby(eye,hub ? null : view,start+(hub ? .002 : .004))) return;
            if (Relocating)
            {
                // The new site may contain previously distant cuts. Resample the
                // boots, landing legs and shadow on their rebuilt colliders.
                Relocating=false;
                if (link.Target==Stage.Planet) Land?.Invoke(landing,null);
            }
            else if (!Ready && completedVisit==link.Visit)
            {
                if (liveJoin && (!CrewReady || Time.unscaledTime-hostPose.received>.5f)) return;
                syncedVisit=link.Visit;
                PlayLog.Event($"ice sync ready visit={link.Visit} stage={link.Target}");
                if (link.Target==Stage.Planet) Land?.Invoke(landing,liveJoin ? hostPose : null);
            }
        }
    }
}
