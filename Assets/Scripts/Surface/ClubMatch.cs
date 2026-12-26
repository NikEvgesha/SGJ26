using System;
using System.IO;
using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    internal enum Table : byte { Hockey, Checkers, Darts }
    internal enum ClubAction : byte { Join, Leave, Practice, Aim, Move, Throw, Door }

    internal sealed class ClubMatch
    {
        internal const ulong Empty=ulong.MaxValue, Bot=ulong.MaxValue-1;
        internal readonly Table Game;
        internal readonly ulong[] Seats={Empty,Empty};
        internal readonly int[] Points=new int[2];
        internal int Turn, Result=-1, Throws, Last;
        internal uint Version;
        internal bool Playing => Seats[1]!=Empty && Result<0;
        internal readonly Draughts Board=new();
        internal readonly Vector2[] Handles=new Vector2[2], Targets=new Vector2[2];
        internal Vector2 Puck,Velocity,Hit;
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
            botTime=0;
            Board.Reset();
            Serve(0);
        }

        internal int Seat(ulong id) => Seats[0]==id ? 0 : Seats[1]==id ? 1 : -1;

        private void Serve(int side)
        {
            Handles[0]=Targets[0]=new Vector2(0,-1.27f);
            Handles[1]=Targets[1]=new Vector2(0,1.27f);
            Puck=Vector2.zero;
            Velocity=new Vector2(.51f,side==0 ? -1.17f : 1.17f);
            Delay=Game==Table.Hockey?.84f:0;
            stalled=0;
        }

        private void HitHandle(int side,float dt)
        {
            Vector2 goal=Targets[side];
            goal.x=Mathf.Clamp(goal.x,-.82f,.82f);
            goal.y=side==0 ? Mathf.Clamp(goal.y,-1.565f,-.13f) : Mathf.Clamp(goal.y,.13f,1.565f);
            var prev=Handles[side];
            Vector2 handle=Handles[side]=Vector2.MoveTowards(prev,goal,dt*(Seats[side]==Bot ? 2.3f : 5.6f));
            var d=Puck-handle;
            if (d.sqrMagnitude>=.205f*.205f) return;
            var n=d.sqrMagnitude<1e-8f ? Vector2.right : d.normalized;
            Puck=handle+n*.205f;
            float speed=Vector2.Dot(Velocity-(handle-prev)/dt,n);
            if (speed<0) Velocity=Vector2.ClampMagnitude(Velocity-1.87f*speed*n,6.6f);
        }

        // Small deterministic integration steps prevent tunnelling through a moving striker.
        private void Hockey(float dt)
        {
            if (Seats[1]==Bot)
                Targets[1]=Puck.y>0 ? new Vector2(Puck.x,Puck.y-.15f) : new Vector2(Puck.x*.6f,1.33f);
            Puck+=Velocity*dt;
            for (int s=0;s<2;s++) HitHandle(s,dt);
            Velocity*=1-.12f*dt;
            if (Mathf.Abs(Puck.x)>.88f)
            {
                Puck.x=Mathf.Sign(Puck.x)*.88f;
                Velocity.x=-Mathf.Sign(Puck.x)*Mathf.Abs(Velocity.x)*.96f;
            }
            if (Mathf.Abs(Puck.y)>1.62f)
            {
                if (Mathf.Abs(Puck.x)<.23f)
                {
                    int goal=Puck.y>0?0:1;
                    if (++Points[goal]>=10) Result=goal;
                    else Serve(1-goal);
                    Version++;
                    return;
                }
                Puck.y=Mathf.Sign(Puck.y)*1.62f;
                Velocity.y=-Mathf.Sign(Puck.y)*Mathf.Abs(Velocity.y)*.96f;
            }
            stalled=Velocity.sqrMagnitude<.0324f ? stalled+dt : 0;
            if (stalled>1.3f) Serve(Puck.y>0?1:0);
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
                Targets[side]=point;
                return true;
            }
            if (side!=Turn) return false;
            if (Game==Table.Checkers && action==ClubAction.Move)
            {
                if (!Board.Move((int)point.x,(int)point.y,ref Turn,ref Result)) return false;
            }
            else if (Game==Table.Darts && action==ClubAction.Throw && Delay<=0)
            {
                Hit=Vector2.ClampMagnitude(point,.76f)+Vector2.up*((force-.58f)*.85f);
                Last=Score(Hit);
                Points[side]+=Last;
                Throws++;
                if (Throws==20) Result=Points[0]==Points[1]?2:Points[0]>Points[1]?0:1;
                Turn=1-Turn;
                Delay=1.15f;
            }
            else return false;
            Version++;
            return true;
        }

        internal void Tick(float dt)
        {
            if (!Playing) return;
            if (Delay>0) { Delay=Mathf.Max(0,Delay-dt); return; }
            if (Game==Table.Hockey)
            {
                int n=Mathf.CeilToInt(dt*180);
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
            else Play(1,ClubAction.Throw,UnityEngine.Random.insideUnitCircle*.4f,.58f);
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
                case Table.Hockey: Put(w,Puck); Put(w,Handles[0]); Put(w,Handles[1]); break;
                case Table.Checkers: w.Write(Board.Cells); w.Write(Board.Taken); w.Write((sbyte)Board.Forced); break;
                case Table.Darts: w.Write((byte)Throws); w.Write((byte)Last); Put(w,Hit); break;
            }
        }

        internal void Read(BinaryReader r)
        {
            Version=r.ReadUInt32(); Seats[0]=r.ReadUInt64(); Seats[1]=r.ReadUInt64();
            Result=r.ReadSByte(); Turn=r.ReadByte(); Delay=r.ReadSingle();
            Points[0]=r.ReadUInt16(); Points[1]=r.ReadUInt16();
            switch (Game)
            {
                case Table.Hockey: Puck=Get(r); Handles[0]=Get(r); Handles[1]=Get(r); break;
                case Table.Checkers:
                    r.Read(Board.Cells,0,64);
                    Board.Taken=r.ReadUInt64(); Board.Forced=r.ReadSByte();
                    Board.Generate(Turn);
                    break;
                case Table.Darts: Throws=r.ReadByte(); Last=r.ReadByte(); Hit=Get(r); break;
            }
        }
    }
}
