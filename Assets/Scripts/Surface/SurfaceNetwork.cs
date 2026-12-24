using System;
using System.IO;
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
        bool Send(byte[] packet, bool reliable);
        bool SendTo(ulong peer, byte[] packet, bool reliable);
    }

    internal struct SurfacePose
    {
        public Vector3 up, look;
        public bool firing, lance;
        public float received, height, crouch;
        public Vector3 Eye => up * (height + PlanetIce.EyeHeight - PlanetIce.CrouchDrop*crouch);
    }

    // Only the host raycasts and integrates heat. A guest reports its pose and trigger,
    // never a target tile, a duration, or a science award.
    internal sealed class SurfaceNetwork : IDisposable
    {
        private enum Kind : byte { Snapshot, Snow, Input, Crew }
        private readonly ExpeditionLink link;
        private readonly Planet planet;
        private readonly HashSet<int> changed = new();
        private readonly HashSet<int> moved=new();
        private float nextCheck;
        private bool sentFire;
        private const int BatchSize=8, MaxStrokes=128, MaxBlocksPerStroke=128;
        private readonly List<IceVolume.Stroke> cuts=new();
        private readonly Queue<byte[]> received=new();
        private bool finishing;
        private readonly IceVolume source;
        private readonly Camera view;
        private const int PoseBytes=7*sizeof(float)+2;
        private sealed class Outbox
        {
            public bool first=true, ready;
            public readonly Queue<int> queue=new();
            public readonly HashSet<int> pending=new();

            public readonly List<IceVolume.Stroke> cuts=new();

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
        private bool loading;
        private float heatTime;
        private readonly List<ulong> expired = new();
        internal readonly Dictionary<ulong,SurfacePose> Others = new();
        private float nextSend;
        private ulong room;
        private uint sequence, lastCrew;
        private readonly Dictionary<ulong,uint> lastInput = new();
        internal bool Ready { get; private set; }
        internal event Action<Vector3> Land;

        internal SurfaceNetwork(Planet planet, ExpeditionLink link)
        {
            this.planet=planet;
            this.link=link;
            link.Received+=Receive;
            source=planet.Ice.Volume;
            view=planet.GetComponent<SurfaceSession>()?.View;
            if (link.IsHost && link.LobbyId!=0) source.Carved+=cuts.Add;
            Ready=true;
            CheckRoom();
        }

        public void Dispose()
        {
            link.Received-=Receive;
            source.Carved-=cuts.Add;
        }

        internal void CheckRoom()
        {
            if (room==link.LobbyId) return;
            room=link.LobbyId;
            Ready=room==0 || link.IsHost;
            peers.Clear();
            loading=finishing=false;
            received.Clear();
            cuts.Clear();
            heatTime=0;
            changed.Clear();
            moved.Clear();
            nextCheck=0;
            Others.Clear();
            lastInput.Clear();
            sequence=lastCrew=0;
        }

        internal void Step(SurfacePose local, float dt)
        {
            CheckRoom();
            if (room!=0 && !link.IsHost) ApplySnow(local.Eye);
            if (!Ready) return;
            float now=Time.unscaledTime;
            if (room==0 || link.IsHost)
            {
                expired.Clear();
                foreach (ulong id in peers.Keys)
                    if (!Connected(id)) expired.Add(id);
                foreach (ulong id in expired)
                {
                    Others.Remove(id);
                    peers.Remove(id);
                    lastInput.Remove(id);
                }
                heatTime+=dt;
                if (heatTime>=1f/30)
                {
                    if (local.firing) Heat(link.LocalPeerId,local,heatTime);
                    foreach (var pair in Others)
                        if (pair.Value.firing && now-pair.Value.received<.24f) Heat(pair.Key,pair.Value,heatTime);
                    if (now>=nextCheck)
                    {
                        nextCheck=now+.10f;
                        planet.Ice.Volume.Settle(local,Others,moved);
                        if (moved.Count>0)
                        {
                            foreach (var peer in peers.Values) peer.Include(moved);
                            moved.Clear();
                        }
                    }
                    planet.Ice.Volume.Flush();
                    heatTime=0;
                }
                if (room==0) { changed.Clear(); return; }
            }
            if (now<nextSend && (link.IsHost || sentFire==local.firing)) return;
            nextSend=now+.05f;
            if (!link.IsHost)
            {
                sentFire=local.firing;
                link.Send(Poses(local),false);
                return;
            }
            byte[] broadcast=null;
            foreach (ulong id in link.ConnectedPeers)
            {
                if (!peers.TryGetValue(id,out var peer))
                {
                    peers[id]=peer=new Outbox();
                    peer.Include(planet.Ice.Volume.Modified);
                }
                else peer.Append(cuts);
                if (peer.first || peer.queue.Count>0 || peer.cuts.Count>0) SendSnow(id,peer,local,ref broadcast);
            }
            changed.Clear();
            cuts.Clear();
            if (peers.Count>0) link.Send(Poses(local),false);
        }

        private bool Connected(ulong id)
        {
            foreach (var peer in link.ConnectedPeers) if (peer==id) return true;
            return false;
        }

        private void Heat(ulong player,SurfacePose pose,float dt)
        {
            var ice=planet.Ice;
            var tool=link.Lab.Tool(pose.lance);
            if (ice.Aim(pose.Eye,pose.look,out var hit,out bool allowed,tool.Reach) && allowed)
                link.Stats.Credit(player,ice.Thaw(hit,pose.look,dt,changed,tool));
        }

        // Initial sync and repair packets carry complete blocks. Live packets carry
        // only host-approved cuts. A block awaiting its baseline already includes
        // every cut up to the tick it is sent, so skip those IDs in the replay.
        private void SendSnow(ulong id,Outbox peer,SurfacePose host,ref byte[] broadcast)
        {
            if (!link.CanStreamIce(id)) return;
            bool shared=!peer.first && peer.queue.Count==0 && peer.cuts.Count==cuts.Count;
            if (shared && broadcast!=null)
            {
                if (link.SendTo(id,broadcast,true)) peer.cuts.Clear();
                return;
            }
            using var stream=new MemoryStream(1024);
            using var w=new BinaryWriter(stream);
            w.Write((byte)(peer.first ? Kind.Snapshot : Kind.Snow));
            if (peer.first)
            {
                w.Write(planet.WorldSeed);
                w.Write(planet.MountainSeed);
                Write(w,host.up);
            }
            w.Write(planet.Ice.Volume.Removed);
            w.Write((ushort)peer.cuts.Count);
            foreach (var cut in peer.cuts)
            {
                Write(w,cut.Point);
                w.Write(cut.Radius);
                w.Write(cut.Heat);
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
                planet.Ice.Volume.WriteBlock(w,index);
                if (++sent==BatchSize || stream.Length>=8192) break;
            }
            stream.Position=header;
            w.Write(sent==peer.queue.Count);
            w.Write((byte)sent);
            var payload=stream.ToArray();
            if (shared) broadcast=payload;
            if (!link.SendTo(id,payload,true)) return;
            peer.first=false;
            peer.cuts.Clear();
            for (int i=0;i<sent;i++) peer.pending.Remove(peer.queue.Dequeue());
            if (peer.queue.Count==0) peer.ready=true;
        }

        private byte[] Poses(SurfacePose pose)
        {
            using var stream=new MemoryStream(160);
            using var w=new BinaryWriter(stream);
            w.Write((byte)(link.IsHost ? Kind.Crew : Kind.Input));
            w.Write(++sequence);
            if (link.IsHost)
            {
                w.Write((byte)(Others.Count+1));
                w.Write(link.LocalPeerId);
            }
            WritePose(w,pose);
            if (link.IsHost)
                foreach (var pair in Others)
                {
                    w.Write(pair.Key);
                    var other=pair.Value;
                    if (Time.unscaledTime-other.received>=.24f) other.firing=false;
                    WritePose(w,other);
                }
            return stream.ToArray();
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
            w.Write((byte)((pose.firing ? 1 : 0) | (pose.lance ? 2 : 0)));
            w.Write((byte)Mathf.RoundToInt(pose.crouch*255));
        }

        private static Vector3 Direction(BinaryReader r)
        {
            Vector3 v=new(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
            if (!(Mathf.Abs(v.sqrMagnitude-1)<.01f)) throw new InvalidDataException();
            return v.normalized;
        }

        private SurfacePose ReadPose(BinaryReader r)
        {
            var pose=new SurfacePose
            {
                up=Direction(r), look=Direction(r), height=r.ReadSingle(), received=Time.unscaledTime
            };
            byte flags=r.ReadByte();
            pose.firing=(flags&1)!=0;
            pose.lance=(flags&2)!=0 && link.Lab.HasLance;
            pose.crouch=r.ReadByte()/255f;
            if (!(pose.height>planet.Radius*.8f && pose.height<planet.Radius*1.5f))
                throw new InvalidDataException();
            return pose;
        }

        private void Receive(ulong sender,byte[] packet)
        {
            CheckRoom();
            if (room==0 || !Connected(sender)) return;
            try
            {
                using var r=new BinaryReader(new MemoryStream(packet,false));
                var kind=(Kind)r.ReadByte();
                if (link.IsHost)
                {
                    if (kind!=Kind.Input || !peers.TryGetValue(sender,out var peer) || !peer.ready || packet.Length!=5+PoseBytes) return;
                    uint seq=r.ReadUInt32();
                    if (lastInput.TryGetValue(sender,out var last) && seq<=last) return;
                    var pose=ReadPose(r);
                    if (Mathf.Abs(Vector3.Dot(pose.up,pose.look))>.9995f) return;
                    if (Others.TryGetValue(sender,out var prev))
                    {
                        float maxDistance=.35f+4f*link.Lab.SprintFactor*(Time.unscaledTime-prev.received);
                        if (Vector3.Distance(prev.up,pose.up)*planet.Radius>maxDistance) return;
                    }
                    lastInput[sender]=seq;
                    Others[sender]=pose;
                    return;
                }
                if ((kind==Kind.Snapshot && !Ready) || kind==Kind.Snow)
                    received.Enqueue(packet);
                else if (Ready && kind==Kind.Crew)
                {
                    uint seq=r.ReadUInt32();
                    int count=r.ReadByte();
                    if (seq<=lastCrew || count<1 || count>PlanetSteamSession.PlayerLimit ||
                        packet.Length!=6+count*(sizeof(ulong)+PoseBytes)) return;
                    lastCrew=seq;
                    Others.Clear();
                    for (int i=0;i<count;i++)
                    {
                        ulong peer=r.ReadUInt64();
                        var pose=ReadPose(r);
                        if (peer!=link.LocalPeerId) Others[peer]=pose;
                    }
                }
            }
            catch (Exception ex) when (ex is IOException || ex is InvalidDataException)
            {
                Debug.LogWarning("Ignored incomplete surface packet.");
            }
        }

        // Steam can deliver an entire burst in one Update. Fold nearby changes
        // together before cooking colliders, and share the work across frames.
        private void ApplySnow(Vector3 eye)
        {
            var volume=planet.Ice.Volume;
            double start=Time.realtimeSinceStartupAsDouble;
            bool applied=false;
            while (!finishing && received.Count>0)
            {
                byte[] packet=received.Dequeue();
                try
                {
                    using var r=new BinaryReader(new MemoryStream(packet,false));
                    if ((Kind)r.ReadByte()==Kind.Snapshot)
                    {
                        int seed=r.ReadInt32(), mountains=r.ReadInt32();
                        landing=Direction(r);
                        planet.LoadSurface(seed,mountains);
                        volume=planet.Ice.Volume;
                        loading=true;
                    }
                    if (!Ready && !loading) continue;
                    double removed=r.ReadDouble();
                    int strokes=r.ReadUInt16();
                    if (strokes>MaxStrokes || !(removed>=0 && removed<double.MaxValue))
                        throw new InvalidDataException();
                    for (int i=0;i<strokes;i++)
                    {
                        Vector3 point=new(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                        float radius=r.ReadSingle();
                        int heat=r.ReadInt32(), count=r.ReadUInt16();
                        if (!(radius>0 && radius<=4 && point.sqrMagnitude<1000000) || heat<=0 || count>MaxBlocksPerStroke)
                            throw new InvalidDataException();
                        for (int j=0;j<count;j++) volume.Replay(r.ReadUInt16(),point,radius,heat);
                    }
                    bool last=r.ReadBoolean();
                    int blocks=r.ReadByte();
                    if (blocks>BatchSize) throw new InvalidDataException();
                    for (int i=0;i<blocks;i++) volume.ReadBlock(r);
                    volume.Removed=removed;
                    applied=true;
                    if (last && loading) finishing=true;
                }
                catch (Exception ex) when (ex is IOException || ex is InvalidDataException)
                {
                    Debug.LogWarning("Ignored incomplete ice update.");
                }
                if (Time.realtimeSinceStartupAsDouble-start>=.0015) break;
            }
            if (applied) planet.SetEquatorMelt(volume.MeltFraction);
            if (!Ready && loading) eye=landing*(planet.Radius+2f);
            if (volume.FlushNearby(eye,view,start+.004) && finishing)
            {
                Ready=true;
                loading=finishing=false;
                Land?.Invoke(landing);
            }
        }
    }
}
