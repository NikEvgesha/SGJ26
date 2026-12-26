using System;
using System.IO;
using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    // One independent match per physical table. ExpeditionLink scopes all packets to this visit.
    internal sealed class StationClub : IDisposable
    {
        private const byte Input=171, Snapshot=172;
        internal const int MuseumDoor=4, GardenDoor=5;
        [Flags]
        private enum Doors : byte { Washroom=1, Museum=2, Garden=4 }
        private Doors doors;
        internal readonly ClubMatch[] Games={new(Table.Hockey),new(Table.Checkers),new(Table.Darts)};
        private readonly ExpeditionLink link;
        private readonly StationCrew crew;
        private float nextSync, nextAim,doorDebounce;
        private uint sent,received;
        internal bool Open
        {
            get => (doors&Doors.Washroom)!=0;
            set => doors=value ? doors|Doors.Washroom : doors&~Doors.Washroom;
        }
        internal bool MuseumOpen => (doors&Doors.Museum)!=0;
        internal bool GardenOpen => (doors&Doors.Garden)!=0;
        internal bool MuseumUnlocked => link.Shift>=1;
        internal bool GardenUnlocked => link.Progress.Melted>=IceOcean.UnlockFraction;
        internal readonly ulong Me;
        internal bool Solo => link.LobbyId==0;

        internal StationClub(ExpeditionLink link,StationCrew crew)
        {
            this.link=link;
            this.crew=crew;
            Me=link.LocalPeerId;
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
            if (p.z<6.47f && p.z>=6.47f-2.15f && Mathf.Abs(p.x-12.85f)<1.7f) return GardenDoor;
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
                nextAim=Time.unscaledTime+.025f;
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
            if ((action==ClubAction.Door)!=(index>=Games.Length)) return;
            if ((action==ClubAction.Join || action==ClubAction.Door) && id!=Me &&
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
            if (action==ClubAction.Join && Active(id)==null && game.Seats[1]==ClubMatch.Empty)
            {
                if (game.Seats[0]==ClubMatch.Empty)
                {
                    game.Seats[0]=id;
                    if (Solo) game.Seats[1]=ClubMatch.Bot;
                }
                else game.Seats[1]=id;
                game.Version++;
            }
            else if (action==ClubAction.Leave && side>=0) game.Reset();
            else if (action==ClubAction.Practice && side==0 && game.Seats[1]==ClubMatch.Empty)
            {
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
            // Header + 3 common records + puck/handles, checkers, last throw.
            if (link.Leader || data[0]!=Snapshot || data.Length!=6+3*30+24+73+10) return;
            using var reader=new BinaryReader(new MemoryStream(data,false));
            reader.ReadByte();
            uint seq=reader.ReadUInt32();
            if (seq<=received) return;
            var incoming=(Doors)reader.ReadByte();
            if ((incoming&~(Doors.Washroom|Doors.Museum|Doors.Garden))!=0) return;
            received=seq;
            doors=incoming;
            foreach (var game in Games) game.Read(reader);
        }

        internal void Tick(float dt)
        {
            if (!link.Leader) return;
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
            if (link.ConnectedPeers.Count==0 || Time.unscaledTime<nextSync) return;
            nextSync=Time.unscaledTime+(Games[0].Playing ? 1f/30 : .12f);
            using var s=new MemoryStream(224);
            using var w=new BinaryWriter(s);
            w.Write(Snapshot); w.Write(++sent); w.Write((byte)doors);
            foreach (var game in Games) game.Write(w);
            link.Send(s.ToArray(),false);
        }
    }
}
