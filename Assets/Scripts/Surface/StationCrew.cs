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
        private const byte PosePacket=170;
        private const int PlayerBytes=sizeof(ulong)+4*sizeof(float)+1;
        internal struct DeckPose
        {
            internal Vector3 eye;
            internal float yaw,crouch;
            internal SuitStyle style;
        }
        private readonly Dictionary<ulong,DeckPose> poses=new(),incoming=new();
        private readonly Dictionary<ulong,uint> sequences=new();
        private readonly MemoryStream output=new(6+(PlayerBytes+SuitStyle.Bytes)*PlanetSteamSession.PlayerLimit);
        private readonly BinaryWriter writer;
        private uint sequence;
        private SuitStyle lastSent;
        private bool appearanceChanged=true;
        private readonly Dictionary<ulong,SurfaceGear> suits=new();
        internal Dictionary<ulong,SurfaceGear> Suits => suits;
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
            writer=new BinaryWriter(output);
            link.Received+=Receive;
            link.PeerClosed+=DropPeer;
        }

        private void DropPeer(ulong id)
        {
            poses.Remove(id);
            sequences.Remove(id);
        }

        private bool visible=true;
        internal StationClub Club;
        internal ClubView Pieces;
        internal void Visible(bool show)
        {
            visible=show;
            foreach (var suit in suits.Values) suit.Visible(show);
        }

        internal int AppendShadows(Vector4[] points,int used)
        {
            if (visible)
                foreach (var model in suits.Values)
                    if (used<points.Length) points[used++]=model.Position;
            return used;
        }

        internal void Tick(Vector3 eye,float yaw,float crouch,bool reliable=false)
        {
            if (link.IsHost)
            {
                gone.Clear();
                foreach (var id in poses.Keys) if (!Connected(id)) gone.Add(id);
                foreach (var id in gone) DropPeer(id);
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
                if (!visible || link.IsPassenger(pair.Key)) continue;
                if (!suits.TryGetValue(pair.Key,out var suit))
                    suits[pair.Key]=suit=new SurfaceGear(root,false,true);
                var p=pair.Value;
                if (Club!=null && Pieces!=null &&
                    suit.Furniture(Club.PlaceOf(pair.Key),p.style,Pieces,Time.unscaledDeltaTime)) continue;
                var pose=new SurfacePose {up=Vector3.up,look=Quaternion.Euler(0,p.yaw,0)*Vector3.forward,crouch=p.crouch,style=p.style};
                suit.Place(p.eye,pose,default);
            }
            if (link.ConnectedPeers.Count==0) return;
            var local=SuitStyle.Current;
            if (!local.Same(lastSent)) appearanceChanged=true;
            if (!reliable && !appearanceChanged && Time.unscaledTime<nextSend) return;
            nextSend=Time.unscaledTime+.05f;
            output.SetLength(0);
            WritePacket(writer,++sequence,link.LocalPeerId,new DeckPose{eye=eye,yaw=yaw,crouch=crouch,style=local},link.IsHost?poses:null);
            if (link.Send(output.ToArray(),reliable || appearanceChanged))
            {
                sent++;
                lastSent=local;
                appearanceChanged=false;
            }
            else failed++;
            if (Time.unscaledTime>=nextSample)
            {
                nextSample=Time.unscaledTime+5;
                PlayLog.Event($"hub pos={eye:F1} poses={poses.Count} sent={sent} lostSend={failed} received={received} rejected={rejected} aboard={link.PassengerCount}");
                sent=received=rejected=failed=0;
            }
        }

        internal bool TryStyle(ulong id,out SuitStyle style)
        {
            if (id==link.LocalPeerId) { style=SuitStyle.Current; return true; }
            bool found=poses.TryGetValue(id,out var p);
            style=p.style;
            return found;
        }

        internal bool EyeOf(ulong id,out Vector3 eye)
        {
            bool found=poses.TryGetValue(id,out var p);
            eye=p.eye;
            return found;
        }

        private bool Connected(ulong id)
        {
            foreach (var peer in link.ConnectedPeers) if (peer==id) return true;
            return false;
        }

        internal static void WritePacket(BinaryWriter w,uint seq,ulong local,DeckPose self,Dictionary<ulong,DeckPose> others)
        {
            void WritePlayer(ulong id,DeckPose p)
            {
                w.Write(id); w.Write(p.eye.x); w.Write(p.eye.y); w.Write(p.eye.z);
                w.Write(p.yaw); w.Write((byte)Mathf.RoundToInt(p.crouch*255));
                p.style.Write(w);
            }
            w.Write(PosePacket);
            w.Write(seq);
            w.Write((byte)(1+(others?.Count??0)));
            WritePlayer(local,self);
            if (others!=null) foreach (var pair in others) WritePlayer(pair.Key,pair.Value);
        }

        // Validate a complete frame before replacing the last visible crew. The
        // first row must be the sender, and only a host can relay other rows.
        internal static bool TryReadPacket(byte[] packet,ulong sender,bool host,uint last,
            Dictionary<ulong,DeckPose> staged,out uint seq)
        {
            seq=0;
            if (packet.Length<6 || packet[0]!=PosePacket) return false;
            int count=packet[5];
            if (count<1 || count>(host?1:PlanetSteamSession.PlayerLimit) ||
                packet.Length<6+count*(PlayerBytes+SuitStyle.MinBytes) ||
                packet.Length>6+count*(PlayerBytes+SuitStyle.Bytes)) return false;
            try
            {
                using var reader=new BinaryReader(new MemoryStream(packet,false));
                reader.ReadByte();
                seq=reader.ReadUInt32();
                if (seq<=last) return false;
                reader.ReadByte();
                staged.Clear();
                for (int i=0;i<count;i++)
                {
                    ulong id=reader.ReadUInt64();
                    if (id==0 || i==0 && id!=sender || staged.ContainsKey(id)) return false;
                    Vector3 p=new(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
                    float yaw=reader.ReadSingle(),crouch=reader.ReadByte()/255f;
                    // A player can jump from the top of a backrest, then fall into the aisle.
                    float ceiling=p.z>=4 ? 3.31f+StationSeats.Back : 3.31f;
                    if (!StationView.WithinDeck(p) || !(p.y>=1.19f && p.y<=ceiling && Mathf.Abs(yaw)<=360)) return false;
                    staged[id]=new DeckPose{eye=p,yaw=yaw,crouch=crouch,style=SuitStyle.Read(reader)};
                }
                return reader.BaseStream.Position==packet.Length;
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException) { return false; }
        }

        private void Receive(ulong sender,byte[] packet)
        {
            if (packet.Length==0 || packet[0]!=PosePacket) return;
            sequences.TryGetValue(sender,out uint last);
            if (!TryReadPacket(packet,sender,link.IsHost,last,incoming,out uint seq)) { rejected++; return; }
            sequences[sender]=seq;
            if (link.IsHost)
            {
                var p=incoming[sender];
                if (!poses.TryGetValue(sender,out var old) || !p.style.Same(old.style)) appearanceChanged=true;
                poses[sender]=p;
            }
            else
            {
                poses.Clear();
                foreach (var row in incoming) if (row.Key!=link.LocalPeerId) poses[row.Key]=row.Value;
            }
            received++;
        }

        public void Dispose()
        {
            link.Received-=Receive;
            link.PeerClosed-=DropPeer;
            writer.Dispose();
            foreach (var suit in suits.Values) suit.Dispose();
        }
    }
}
