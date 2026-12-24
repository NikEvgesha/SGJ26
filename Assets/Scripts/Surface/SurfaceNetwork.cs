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
        private const int BatchSize=8;
        private const int PoseBytes=7*sizeof(float)+2;
        private sealed class Outbox
        {
            public bool first=true, ready;
            public readonly Queue<int> queue=new();
            public readonly HashSet<int> pending=new();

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
            Ready=true;
            CheckRoom();
        }

        public void Dispose() => link.Received-=Receive;

        internal void CheckRoom()
        {
            if (room==link.LobbyId) return;
            room=link.LobbyId;
            Ready=room==0 || link.IsHost;
            peers.Clear();
            loading=false;
            heatTime=0;
            changed.Clear();
            Others.Clear();
            lastInput.Clear();
            sequence=lastCrew=0;
        }

        internal void Step(SurfacePose local, float dt)
        {
            CheckRoom();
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
                    if (local.firing) Heat(local,heatTime);
                    foreach (var other in Others.Values)
                        if (other.firing && now-other.received<.24f) Heat(other,heatTime);
                    planet.Ice.Volume.Flush();
                    heatTime=0;
                }
                if (room==0) { changed.Clear(); return; }
            }
            if (now<nextSend) return;
            nextSend=now+.05f;
            if (!link.IsHost)
            {
                link.Send(Poses(local),false);
                return;
            }
            foreach (ulong id in link.ConnectedPeers)
            {
                if (!peers.TryGetValue(id,out var peer))
                {
                    peers[id]=peer=new Outbox();
                    peer.Include(planet.Ice.Volume.Modified);
                }
                else peer.Include(changed);
                if (peer.first || peer.queue.Count>0) SendSnow(id,peer,local);
            }
            changed.Clear();
            if (peers.Count>0) link.Send(Poses(local),false);
        }

        private bool Connected(ulong id)
        {
            foreach (var peer in link.ConnectedPeers) if (peer==id) return true;
            return false;
        }

        private void Heat(SurfacePose pose,float dt)
        {
            var ice=planet.Ice;
            var tool=link.Lab.Tool(pose.lance);
            if (ice.Aim(pose.Eye,pose.look,out var hit,out bool allowed,tool.Reach) && allowed)
                ice.Thaw(hit,pose.look,dt,changed,tool);
        }

        // Even a worst-case batch fits the transport limit. Coalesce edits to
        // queued blocks, and keep the queue intact on reliable send failure.
        private void SendSnow(ulong id,Outbox peer,SurfacePose host)
        {
            using var stream=new MemoryStream();
            using var w=new BinaryWriter(stream);
            w.Write((byte)(peer.first ? Kind.Snapshot : Kind.Snow));
            if (peer.first)
            {
                w.Write(planet.WorldSeed);
                w.Write(planet.MountainSeed);
                Write(w,host.up);
            }
            int count=Math.Min(BatchSize,peer.queue.Count);
            w.Write(count==peer.queue.Count);
            w.Write(planet.Ice.Volume.Removed);
            w.Write(count);
            int sent=0;
            foreach (int index in peer.queue)
            {
                planet.Ice.Volume.WriteBlock(w,index);
                if (++sent==count) break;
            }
            if (!link.SendTo(id,stream.ToArray(),true)) return;
            peer.first=false;
            for (int i=0;i<count;i++) peer.pending.Remove(peer.queue.Dequeue());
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
                if (kind==Kind.Snapshot && !Ready)
                {
                    int seed=r.ReadInt32(), mountains=r.ReadInt32();
                    landing=Direction(r);
                    loading=true;
                    planet.LoadSurface(seed,mountains);
                    ReadSnow(r);
                }
                else if ((Ready || loading) && kind==Kind.Snow) ReadSnow(r);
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

        private void ReadSnow(BinaryReader r)
        {
            bool last=r.ReadBoolean();
            double removed=r.ReadDouble();
            int count=r.ReadInt32();
            if ((uint)count>BatchSize || !(removed>=0 && removed<double.MaxValue))
                throw new InvalidDataException();
            var volume=planet.Ice.Volume;
            for (int i=0;i<count;i++) volume.ReadBlock(r);
            volume.Flush();
            volume.Removed=removed;
            planet.SetEquatorMelt(volume.MeltFraction);
            if (last && loading)
            {
                Ready=true;
                loading=false;
                Land?.Invoke(landing);
            }
        }
    }
}
