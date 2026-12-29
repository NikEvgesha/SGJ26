using System;
using System.IO;
using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    // One independent match per physical table. ExpeditionLink scopes all packets to this visit.
    internal sealed class StationClub : IDisposable
    {
        private const byte Input=171, Snapshot=172, DartHistory=173;
        internal const int MuseumDoor=4, GardenDoor=5;
        internal const float GardenZ=7.34f;
        [Flags]
        private enum Doors : byte { Washroom=1, Museum=2, Garden=4 }
        private Doors doors;
        private Doors sentDoors;
        internal readonly ClubMatch[] Games={new(Table.Hockey),new(Table.Checkers),new(Table.Darts)};
        private readonly ExpeditionLink link;
        private readonly StationCrew crew;
        private float nextSync, nextAim,doorDebounce;
        private readonly HockeyMotion projectedIce=new();
        private double clockOffset=double.PositiveInfinity,iceTime,nextPing;
        private float transit;

        internal HockeyMotion VisibleIce
        {
            get
            {
                var game=Games[0];
                if (link.Leader || !game.Playing || game.Delay>0) return game.Ice;
                float age=(float)(Time.realtimeSinceStartupAsDouble-iceTime);
                projectedIce.Project(game.Ice,age,game.Seats[1]==ClubMatch.Bot);
                return projectedIce;
            }
        }

        // No shared wall clock. The lowest arrival offset absorbs the difference
        // between the clocks. Add back the estimated one-way network transit.
        private void StampIce(ulong host,double sentAt)
        {
            double now=Time.realtimeSinceStartupAsDouble;
            clockOffset=Math.Min(clockOffset,now-sentAt);
            if (Games[0].Playing && now>=nextPing)
            {
                transit=Mathf.Clamp((link.PeerPingMilliseconds(host)??0)*.0005f,0,.08f);
                nextPing=now+1;
            }
            iceTime=sentAt+clockOffset-transit;
        }
        private uint sent,received;
        private readonly uint[] broadcast=new uint[3];
        private int peerCount;
        private float nextHistory;
        internal bool Open
        {
            get => (doors&Doors.Washroom)!=0;
            set => doors=value ? doors|Doors.Washroom : doors&~Doors.Washroom;
        }
        internal bool MuseumOpen => (doors&Doors.Museum)!=0;
        internal bool GardenOpen => (doors&Doors.Garden)!=0;
        internal bool MuseumUnlocked => link.Shift>=1;
        internal bool GardenUnlocked => link.Progress.Melted>=IceOcean.UnlockFraction;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // The host can raise either shutter for this visit. There is no network
        // command for bypassing progress and no change to the saved milestones.
        internal void OpenForTest(bool museum,bool garden)
        {
            if (!link.CanTune || link.Target!=Stage.Hub || !link.Lab.Tuning.Active || link.Aboard) return;
            if (museum) doors|=Doors.Museum;
            if (garden) doors|=Doors.Garden;
        }
#endif
        internal readonly ulong Me;
        internal bool Solo => link.LobbyId==0;
        private readonly ulong[] occupied=new ulong[StationSeats.All.Length];
        private bool seatsChanged;
        internal int Resting(ulong id) => Array.IndexOf(occupied,id);
        internal bool Free(int seat) => occupied[seat]==ClubMatch.Empty &&
            (seat>=2 || Games[1].Seats[0]==ClubMatch.Empty);
        internal bool StoolsBusy => occupied[0]!=ClubMatch.Empty || occupied[1]!=ClubMatch.Empty;
        internal int PlaceOf(ulong id)
        {
            int side=Games[0].Seat(id);
            if (side>=0) return StationSeats.All.Length+side;
            side=Games[2].Seat(id);
            if (side>=0) return DartPose.FirstPlace+side;
            side=Games[1].Seat(id);
            return side>=0 ? side : Resting(id);
        }

        internal StationClub(ExpeditionLink link,StationCrew crew)
        {
            this.link=link;
            this.crew=crew;
            Me=link.LocalPeerId;
            Array.Fill(occupied,ClubMatch.Empty);
            link.Received+=Receive;
        }
        public void Dispose() => link.Received-=Receive;
        internal ClubMatch Active(ulong id)
        {
            foreach (var m in Games) if (m.Seat(id)>=0) return m;
            return null;
        }
        internal static int Near(Vector3 p)
        {
            // The two access panels face the approaches, away from the exhibits.
            float x=p.x+8.74f, z=p.z+2.47f;
            if (z<0 && Mathf.Abs(x)<1.5f && x*x+z*z<=2.15f*2.15f) return MuseumDoor;
            if (p.z<GardenZ && p.z>=GardenZ-2.15f && Mathf.Abs(p.x-12.85f)<1.7f) return GardenDoor;
            if (p.z<6.1f) return -1;
            if (Mathf.Abs(p.x+6.87f)<1.1f && p.z>=9.92f) return 3;
            if (Mathf.Abs(p.x+3)<1.32f && p.z>=9.74f) return 2;
            if (Mathf.Abs(p.x-3.85f)<1.97f && Mathf.Abs(p.z-9)<2.12f) return 1;
            if (Mathf.Abs(p.x)<2.15f && Mathf.Abs(p.z-9.35f)<3.04f) return 0;
            return -1;
        }

        internal void Request(int index,ClubAction action,Vector2 p=default,float force=0)
        {
            if (index<0 || index>GardenDoor) return;
            uint version=index>=Games.Length ? 0 : Games[index].Version;
            if (link.Leader) { Apply(Me,index,action,p,force,version); return; }
            if (action==ClubAction.Aim)
            {
                if (Time.unscaledTime<nextAim) return;
                nextAim=Time.unscaledTime+(index==0?1f/60-.0005f:.025f);
            }
            using var s=new MemoryStream();
            using var w=new BinaryWriter(s);
            w.Write(Input); w.Write((byte)index); w.Write((byte)action);
            w.Write(version); w.Write(p.x); w.Write(p.y); w.Write(force);
            link.Send(s.ToArray(),action!=ClubAction.Aim);
        }

        private void Apply(ulong id,int index,ClubAction action,Vector2 p,float force,uint version)
        {
            if (link.Target!=Stage.Hub || index>GardenDoor || link.IsPassenger(id)) return;
            if (action==ClubAction.Stand)
            {
                int seat=Resting(id);
                if (seat>=0) { occupied[seat]=ClubMatch.Empty; seatsChanged=true; }
                return;
            }
            if (Resting(id)>=0) return;
            if (action==ClubAction.Sit)
            {
                int seat=(int)p.x;
                if (index!=1 || (uint)seat>=occupied.Length || !Free(seat) || Active(id)!=null) return;
                if (id!=Me && (!crew.EyeOf(id,out var at) || !StationSeats.InReach(at,seat))) return;
                occupied[seat]=id;
                seatsChanged=true;
                return;
            }
            if (index==1 && StoolsBusy) return;
            if ((action==ClubAction.Door)!=(index>=Games.Length)) return;
            if ((action==ClubAction.Join || action==ClubAction.Practice || action==ClubAction.Door) && id!=Me &&
                (!crew.EyeOf(id,out var eye) || Near(eye)!=index)) return;
            if (action==ClubAction.Door)
            {
                if (Active(id)!=null) return;
                // Only the washroom toggles. Parallel requests must never close a passage.
                switch (index)
                {
                    case 3 when Time.unscaledTime>=doorDebounce:
                        Open=!Open;
                        doorDebounce=Time.unscaledTime+.55f;
                        break;
                    case MuseumDoor when MuseumUnlocked && !MuseumOpen:
                        doors|=Doors.Museum;
                        break;
                    case GardenDoor when GardenUnlocked && !GardenOpen:
                        doors|=Doors.Garden;
                        break;
                    default: return;
                }
                nextSync=0;
                return;
            }
            var game=Games[index];
            int side=game.Seat(id);
            if (action==ClubAction.Join && !Solo && version==game.Version &&
                Active(id)==null && game.Seats[1]==ClubMatch.Empty)
            {
                game.Seats[game.Waiting?1:0]=id;
                game.Version++;
            }
            else if (action==ClubAction.Leave && side>=0) game.Reset();
            else if (action==ClubAction.Practice && version==game.Version &&
                (side==0 || game.Seats[0]==ClubMatch.Empty && Active(id)==null) && game.Seats[1]==ClubMatch.Empty)
            {
                // Claim both seats atomically. A guest cannot take an already advertised place.
                game.Seats[0]=id;
                game.Seats[1]=ClubMatch.Bot;
                game.Version++;
            }
            else if (side<0 || version!=game.Version || !game.Play(side,action,p,force)) return;
            if (action!=ClubAction.Aim) nextSync=0;
        }

        private void Receive(ulong id,byte[] data)
        {
            if (link.Target!=Stage.Hub || data.Length==0) return;
            if (link.Leader && data[0]==Input && data.Length==19)
            {
                using var r=new BinaryReader(new MemoryStream(data,3,16,false));
                uint version=r.ReadUInt32();
                Apply(id,data[1],(ClubAction)data[2],new Vector2(r.ReadSingle(),r.ReadSingle()),r.ReadSingle(),version);
            }
            // A separate record keeps the regular puck snapshot small. Late arrivals
            // can reconstruct earlier throws without replaying their flight animations.
            if (!link.Leader && data[0]==DartHistory)
            {
                var darts=Games[2];
                if (darts.Throws<2 || data.Length!=5+8*(darts.Throws-1)) return;
                using var history=new BinaryReader(new MemoryStream(data,false));
                history.ReadByte();
                if (history.ReadUInt32()!=darts.Version) return;
                for (int i=0;i<darts.Throws-1;i++)
                {
                    var hit=new Vector2(history.ReadSingle(),history.ReadSingle());
                    if (!(hit.sqrMagnitude<2.56f)) return;
                    darts.Hits[i]=hit;
                    darts.HitMask|=1u<<i;
                }
                return;
            }
            const int header=6+sizeof(double)+3*30+HockeyMotion.Bytes+75+ClubMatch.DartBytes;
            if (link.Leader || data[0]!=Snapshot || data.Length<header ||
                (data.Length-header)%9!=0 || data.Length>header+PlanetSteamSession.PlayerLimit*9) return;
            using var reader=new BinaryReader(new MemoryStream(data,false));
            reader.ReadByte();
            uint seq=reader.ReadUInt32();
            if (seq<=received) return;
            var incoming=(Doors)reader.ReadByte();
            if ((incoming&~(Doors.Washroom|Doors.Museum|Doors.Garden))!=0) return;
            double sentAt=reader.ReadDouble();
            if (!(sentAt>=0 && sentAt<double.MaxValue)) return;
            received=seq;
            doors=incoming;
            foreach (var game in Games) game.Read(reader);
            StampIce(id,sentAt);
            Array.Fill(occupied,ClubMatch.Empty);
            while (reader.BaseStream.Position<data.Length)
            {
                int seat=reader.ReadByte();
                ulong user=reader.ReadUInt64();
                if (seat<occupied.Length && Free(seat) && Resting(user)<0 && Active(user)==null)
                    occupied[seat]=user;
            }
        }

        internal void Tick(float dt)
        {
            if (!link.Leader)
            {
                Games[2].AdvanceDart(Mathf.Min(dt,.08f),false);
                return;
            }
            for (int i=0;i<occupied.Length;i++)
            {
                ulong id=occupied[i];
                if (id!=ClubMatch.Empty && (id!=Me && !link.Connected(id) || link.IsPassenger(id)))
                {
                    occupied[i]=ClubMatch.Empty;
                    seatsChanged=true;
                }
            }
            foreach (var game in Games)
            {
                foreach (var id in game.Seats)
                    if (id!=ClubMatch.Empty && id!=ClubMatch.Bot &&
                        (id!=Me && !link.Connected(id) || link.IsPassenger(id)))
                    {
                        game.Reset();
                        nextSync=0;
                        break;
                    }
                game.Tick(Mathf.Min(dt,.08f));
            }
            int peers=link.ConnectedPeers.Count;
            bool changed=seatsChanged || peers!=peerCount || doors!=sentDoors;
            peerCount=peers;
            if (peers==0) return;
            for (int i=0;i<Games.Length;i++) changed|=broadcast[i]!=Games[i].Version;
            float now=Time.unscaledTime;
            if (!changed && now+.0005f<nextSync) return;
            float interval=Games[0].Playing ? 1f/60 : Games[2].Drawing ? 1f/30 : .12f;
            nextSync=(changed || now-nextSync>=interval ? now : nextSync)+interval;
            using var s=new MemoryStream(256);
            using var w=new BinaryWriter(s);
            w.Write(Snapshot); w.Write(++sent); w.Write((byte)doors);
            w.Write(Time.realtimeSinceStartupAsDouble);
            foreach (var game in Games) game.Write(w);
            for (int i=0;i<occupied.Length;i++)
                if (occupied[i]!=ClubMatch.Empty) { w.Write((byte)i); w.Write(occupied[i]); }
            if (!link.Send(s.ToArray(),changed)) return;
            seatsChanged=false;
            sentDoors=doors;
            for (int i=0;i<Games.Length;i++) broadcast[i]=Games[i].Version;
            var darts=Games[2];
            if (darts.Throws<2 || !changed && Time.unscaledTime<nextHistory) return;
            nextHistory=Time.unscaledTime+2;
            s.SetLength(0);
            w.Write(DartHistory); w.Write(darts.Version);
            for (int i=0;i<darts.Throws-1;i++) { w.Write(darts.Hits[i].x); w.Write(darts.Hits[i].y); }
            link.Send(s.ToArray(),changed);
        }
    }
}
