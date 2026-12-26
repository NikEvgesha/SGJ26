using System;
using System.Collections.Generic;

namespace LittlePlanet.PlanetSystem
{
    // Russian draughts. Victims block a flying king until the whole jump sequence ends.
    internal sealed class Draughts
    {
        public readonly byte[] Cells=new byte[64]; // 1/2 men, 3/4 kings
        internal readonly List<(int from,int to,int take)> Moves=new();
        internal int Forced=-1,Quiet;
        internal ulong Taken;
        private bool captures;

        internal void Reset()
        {
            Array.Clear(Cells,0,64);
            for (int i=0;i<64;i++)
                if ((i%8+i/8)%2==0) Cells[i]=(byte)(i<24?1:i>=40?2:0);
            Forced=-1;
            Quiet=0;
            Taken=0;
            Generate(0);
        }

        internal void Generate(int turn)
        {
            Moves.Clear();
            captures=Forced>=0;
            for (int i=0;i<64;i++)
            {
                if ((Forced>=0 && Forced!=i) || Cells[i]==0 || (Cells[i]-1)%2!=turn) continue;
                bool king=Cells[i]>2;
                for (int dx=-1;dx<=1;dx+=2)
                for (int dy=-1;dy<=1;dy+=2)
                {
                    int take=-1;
                    for (int x=i%8+dx,y=i/8+dy;(uint)x<8 && (uint)y<8;x+=dx,y+=dy)
                    {
                        int k=x+y*8;
                        if (Cells[k]!=0)
                        {
                            if (take>=0 || (Cells[k]-1)%2==turn || (Taken&(1UL<<k))!=0) break;
                            take=k;
                            continue;
                        }
                        if (take>=0)
                        {
                            if (!captures) { Moves.Clear(); captures=true; }
                            Moves.Add((i,k,take));
                        }
                        else if (!captures && (king || dy==1-2*turn)) Moves.Add((i,k,-1));
                        if (!king) break;
                    }
                }
            }
        }

        internal bool Move(int from,int to,ref int turn,ref int result)
        {
            int victim=-2;
            foreach (var move in Moves) if (move.from==from && move.to==to) victim=move.take;
            if (victim==-2) return false;
            byte piece=Cells[from];
            Cells[from]=0;
            Cells[to]=to/8==7-7*turn ? (byte)(turn+3) : piece;
            Quiet=victim>=0 || piece<3 ? 0 : Quiet+1;
            if (victim>=0)
            {
                Taken|=1UL<<victim;
                Forced=to;
                Generate(turn);
                if (Moves.Count>0) return true;
                for (int i=0;i<64;i++) if ((Taken&(1UL<<i))!=0) Cells[i]=0;
                Taken=0;
                Forced=-1;
            }
            turn=1-turn;
            Generate(turn);
            if (Moves.Count==0) result=1-turn;
            else if (Quiet>=30) result=2;
            return true;
        }
    }
}
