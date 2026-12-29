using System;
using System.IO;
using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    internal enum Table : byte { Hockey, Checkers, Darts }
    internal enum ClubAction : byte { Join, Leave, Practice, Aim, Move, Throw, Door, Sit, Stand, TakeDart }

    internal sealed class ClubMatch
    {
        internal const ulong Empty=ulong.MaxValue, Bot=ulong.MaxValue-1;
        internal const int Goals=10, DartsPerPlayer=10;
        internal readonly Table Game;
        internal readonly ulong[] Seats={Empty,Empty};
        internal readonly int[] Points=new int[2];
        internal int Turn, Result=-1, Throws, Last;
        internal uint Version;
        internal bool Playing => Seats[1]!=Empty && Result<0;
        internal bool Waiting => Seats[0]!=Empty && Seats[1]==Empty;
        internal readonly Vector2[] Hits=new Vector2[2*DartsPerPlayer];
        internal uint HitMask;
        // Draw and release are reliable transitions. The aim between them is
        // replaceable. The final packet locks both the point and the power.
        internal const float Raise=.77f, Release=.21f, Flight=.32f, Recover=.62f;
        internal const int DartBytes=10+4*4;
        internal float DrawTime=-1,DartPower;
        internal Vector2 DartAim;
        internal bool Drawing => DrawTime>=0;
        internal Vector2 Landing => DartAim+Vector2.up*((DartPower-.58f)*.85f);
        internal int Thrower => !Drawing && Delay>0 ? 1-Turn : Turn;
        internal int ScoreFor(int seat)
        {
            if (Game!=Table.Checkers) return Points[seat];
            int left=0;
            for (int i=0;i<64;i++)
                if (Board.Cells[i]!=0 && (Board.Cells[i]-1)%2==seat && (Board.Taken&(1UL<<i))==0) left++;
            return left;
        }
        internal readonly Draughts Board=new();
        internal int MoveFrom=-1,MoveTo=-1;
        internal readonly HockeyMotion Ice=new();
        internal Vector2 Hit;
        internal float Delay;
        private float stalled,botTime;

        internal ClubMatch(Table game)
        {
            Game=game;
            Reset();
        }

        internal void Reset()
        {
            Version++;
            Seats[0]=Seats[1]=Empty;
            Result=-1;
            Turn=Points[0]=Points[1]=Throws=Last=0;
            Hit=default;
            HitMask=0;
            DartAim=default;
            DrawTime=-1;
            DartPower=0;
            botTime=0;
            Board.Reset();
            MoveFrom=MoveTo=-1;
            Serve(0);
        }

        internal int Seat(ulong id) => Seats[0]==id ? 0 : Seats[1]==id ? 1 : -1;

        private void Serve(int side)
        {
            Ice.Handles[0]=Ice.Targets[0]=new Vector2(0,-1.27f);
            Ice.Handles[1]=Ice.Targets[1]=new Vector2(0,1.27f);
            Ice.Puck=Vector2.zero;
            Ice.Velocity=new Vector2(.51f,side==0 ? -1.17f : 1.17f);
            Delay=Game==Table.Hockey?.84f:0;
            stalled=0;
        }

        private void Hockey(float dt)
        {
            int goal=Ice.Step(dt,Seats[1]==Bot);
            if (goal>=0)
            {
                if (++Points[goal]>=Goals) Result=goal;
                else Serve(1-goal);
                Version++;
                return;
            }
            stalled=Ice.Velocity.sqrMagnitude<.0324f ? stalled+dt : 0;
            if (stalled>1.3f) Serve(Ice.Puck.y>0?1:0);
        }

        internal static readonly int[] Ring={20,1,18,4,13,6,10,15,2,17,3,19,7,16,8,11,14,9,12,5};
        internal static int Score(Vector2 p)
        {
            float r=p.magnitude;
            if (r>.48f) return 0;
            if (r<=.02f) return 50;
            if (r<=.05f) return 25;
            int i=Mathf.FloorToInt(Mathf.Atan2(p.x,p.y)*10/Mathf.PI+20.5f)%20;
            return Ring[i]*(r>=.453f?2:r>=.273f && r<=.296f?3:1);
        }

        internal bool Play(int side,ClubAction action,Vector2 point,float force)
        {
            if (side<0 || side>1 || !Playing ||
                !(point.sqrMagnitude<=9000 && force>=0 && force<=1)) return false;
            if (Game==Table.Hockey && action==ClubAction.Aim)
            {
                Ice.Targets[side]=point;
                return true;
            }
            if (side!=Turn) return false;
            if (Game==Table.Checkers && action==ClubAction.Move)
            {
                if (!Board.Move((int)point.x,(int)point.y,ref Turn,ref Result)) return false;
                MoveFrom=(int)point.x;
                MoveTo=(int)point.y;
            }
            else if (Game==Table.Darts && Delay<=0)
            {
                if (action==ClubAction.TakeDart && !Drawing) DrawTime=0;
                else if (!Drawing || action!=ClubAction.Aim && action!=ClubAction.Throw) return false;
                DartAim=Vector2.ClampMagnitude(point,.76f);
                DartPower=force;
                if (action==ClubAction.Aim) return true;
                // A quick tap still plays the complete pickup before release.
                if (action==ClubAction.Throw) Delay=Raise-DrawTime+Release+Flight+Recover;
            }
            else return false;
            Version++;
            return true;
        }

        internal void AdvanceDart(float dt,bool authority)
        {
            if (Drawing) DrawTime=Mathf.Min(Raise,DrawTime+dt);
            if (Delay<=0) return;
            Delay=Mathf.Max(0,Delay-dt);
            if (!Drawing || Delay>Recover) return;
            // A client can animate up to impact but never score or start the
            // next turn until it has the host's confirmed impact.
            if (!authority) { Delay=Recover; return; }
            Hit=Landing;
            Last=Score(Hit);
            Points[Turn]+=Last;
            Hits[Throws]=Hit;
            HitMask|=1u<<Throws;
            Throws++;
            if (Throws==Hits.Length) Result=Points[0]==Points[1]?2:Points[0]>Points[1]?0:1;
            Turn=1-Turn;
            DrawTime=-1;
            Version++;
        }

        internal void Tick(float dt)
        {
            if (Game==Table.Darts)
            {
                AdvanceDart(dt,true);
                if (!Playing || Delay>0 || Turn!=1 || Seats[1]!=Bot) return;
                if (!Drawing)
                {
                    botTime=0;
                    Play(1,ClubAction.TakeDart,UnityEngine.Random.insideUnitCircle*.4f,0);
                }
                botTime+=dt;
                DartPower=.58f*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.52f,1.18f,botTime));
                if (botTime>=1.21f) Play(1,ClubAction.Throw,DartAim,.58f);
                return;
            }
            if (!Playing) return;
            if (Delay>0) { Delay=Mathf.Max(0,Delay-dt); return; }
            if (Game==Table.Hockey)
            {
                int n=HockeyMotion.Steps(dt);
                for (int i=0;i<n && Playing && Delay==0;i++) Hockey(dt/n);
                return;
            }
            if (Turn!=1 || Seats[1]!=Bot || (botTime+=dt)<.85f) return;
            botTime=0;
            if (Game==Table.Checkers)
            {
                var m=Board.Moves[UnityEngine.Random.Range(0,Board.Moves.Count)];
                Play(1,ClubAction.Move,new Vector2(m.from,m.to),0);
            }
        }

        private static void Put(BinaryWriter w,Vector2 p) { w.Write(p.x); w.Write(p.y); }
        private static Vector2 Get(BinaryReader r) => new(r.ReadSingle(),r.ReadSingle());

        internal void Write(BinaryWriter w)
        {
            w.Write(Version); w.Write(Seats[0]); w.Write(Seats[1]);
            w.Write((sbyte)Result); w.Write((byte)Turn); w.Write(Delay);
            w.Write((ushort)Points[0]); w.Write((ushort)Points[1]);
            switch (Game)
            {
                case Table.Hockey:
                    Put(w,Ice.Puck); Put(w,Ice.Velocity);
                    Put(w,Ice.Handles[0]); Put(w,Ice.Handles[1]);
                    Put(w,Ice.Targets[0]); Put(w,Ice.Targets[1]); break;
                case Table.Checkers:
                    w.Write(Board.Cells); w.Write(Board.Taken); w.Write((sbyte)Board.Forced);
                    w.Write((sbyte)MoveFrom); w.Write((sbyte)MoveTo); break;
                case Table.Darts:
                    w.Write((byte)Throws); w.Write((byte)Last); Put(w,Hit);
                    w.Write(DrawTime); Put(w,DartAim); w.Write(DartPower); break;
            }
        }

        internal void Read(BinaryReader r)
        {
            Version=r.ReadUInt32(); Seats[0]=r.ReadUInt64(); Seats[1]=r.ReadUInt64();
            Result=r.ReadSByte(); Turn=r.ReadByte(); Delay=r.ReadSingle();
            Points[0]=r.ReadUInt16(); Points[1]=r.ReadUInt16();
            switch (Game)
            {
                case Table.Hockey:
                    Ice.Puck=Get(r); Ice.Velocity=Get(r);
                    Ice.Handles[0]=Get(r); Ice.Handles[1]=Get(r);
                    Ice.Targets[0]=Get(r); Ice.Targets[1]=Get(r); break;
                case Table.Checkers:
                    r.Read(Board.Cells,0,64);
                    Board.Taken=r.ReadUInt64(); Board.Forced=r.ReadSByte();
                    Board.Generate(Turn);
                    MoveFrom=r.ReadSByte(); MoveTo=r.ReadSByte();
                    break;
                case Table.Darts:
                    int count=r.ReadByte();
                    Last=r.ReadByte(); Hit=Get(r);
                    DrawTime=r.ReadSingle(); DartAim=Get(r); DartPower=r.ReadSingle();
                    if (count==0 || count<Throws) HitMask=0;
                    Throws=Math.Min(count,Hits.Length);
                    if (Throws>0) { Hits[Throws-1]=Hit; HitMask|=1u<<(Throws-1); }
                    break;
            }
        }
    }
}
