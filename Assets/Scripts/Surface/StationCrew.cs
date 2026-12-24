using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    internal sealed class StationCrew : IDisposable
    {
        private readonly ExpeditionLink link;
        private readonly Transform root;
        private const int PlayerBytes=sizeof(ulong)+4*sizeof(float)+1;
        private readonly Dictionary<ulong,(Vector3 eye,float yaw,float crouch)> poses=new();
        private readonly Dictionary<ulong,SurfaceGear> suits=new();
        private readonly List<ulong> gone=new();
        private float nextSend;
        private float nextSample;
        private int sent,received,rejected,failed;
        internal IEnumerable<ulong> Players => poses.Keys;
        internal int Count => link.PlayerCount;

        public StationCrew(ExpeditionLink link,Transform root)
        {
            this.link=link;
            this.root=root;
            link.Received+=Receive;
        }

        internal void Tick(Vector3 eye,float yaw,float crouch)
        {
            if (link.IsHost)
            {
                gone.Clear();
                foreach (var id in poses.Keys) if (!Connected(id)) gone.Add(id);
                foreach (var id in gone) poses.Remove(id);
            }
            gone.Clear();
            foreach (var pair in suits)
                if (!poses.ContainsKey(pair.Key) || link.IsPassenger(pair.Key)) gone.Add(pair.Key);
            foreach (var id in gone)
            {
                suits[id].Dispose();
                suits.Remove(id);
            }
            foreach (var pair in poses)
            {
                if (link.IsPassenger(pair.Key)) continue;
                if (!suits.TryGetValue(pair.Key,out var suit))
                    suits[pair.Key]=suit=new SurfaceGear(root,false,true);
                var p=pair.Value;
                var pose=new SurfacePose {up=Vector3.up,look=Quaternion.Euler(0,p.yaw,0)*Vector3.forward,crouch=p.crouch};
                suit.Place(p.eye,pose,default);
            }
            if (link.ConnectedPeers.Count==0 || Time.unscaledTime<nextSend) return;
            nextSend=Time.unscaledTime+.05f;
            using var stream=new MemoryStream();
            using var w=new BinaryWriter(stream);
            void WritePlayer(ulong id,(Vector3 eye,float yaw,float crouch) p)
            {
                w.Write(id); w.Write(p.eye.x); w.Write(p.eye.y); w.Write(p.eye.z);
                w.Write(p.yaw); w.Write((byte)Mathf.RoundToInt(p.crouch*255));
            }
            WritePlayer(link.LocalPeerId,(eye,yaw,crouch));
            if (link.IsHost)
                foreach (var pair in poses) WritePlayer(pair.Key,pair.Value);
            if (link.Send(stream.ToArray(),false)) sent++;
            else failed++;
            if (Time.unscaledTime>=nextSample)
            {
                nextSample=Time.unscaledTime+5;
                PlayLog.Event($"hub pos={eye:F1} poses={poses.Count} sent={sent} lostSend={failed} received={received} rejected={rejected} aboard={link.PassengerCount}");
                sent=received=rejected=failed=0;
            }
        }

        private bool Connected(ulong id)
        {
            foreach (var peer in link.ConnectedPeers) if (peer==id) return true;
            return false;
        }

        private void Receive(ulong sender,byte[] packet)
        {
            if (packet.Length%PlayerBytes!=0 || packet.Length<PlayerBytes ||
                packet.Length>(link.IsHost ? PlayerBytes : PlayerBytes*PlanetSteamSession.PlayerLimit)) return;
            if (!link.IsHost) poses.Clear();
            using var reader=new BinaryReader(new MemoryStream(packet,false));
            for (int i=0;i<packet.Length;i+=PlayerBytes)
            {
                ulong id=reader.ReadUInt64();
                Vector3 p=new(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
                float yaw=reader.ReadSingle(), crouch=reader.ReadByte()/255f;
                if (link.IsHost && id!=sender || id==link.LocalPeerId) continue;
                if (StationView.WithinDeck(p) && p.y>=1.2f && p.y<=2.2f && Mathf.Abs(yaw)<=360)
                {
                    poses[id]=(p,yaw,crouch);
                    received++;
                }
                else if (++rejected==1) PlayLog.Event($"hub rejected pos={p:F2} yaw={yaw:0}");
            }
        }

        public void Dispose()
        {
            link.Received-=Receive;
            foreach (var suit in suits.Values) suit.Dispose();
        }
    }
}
