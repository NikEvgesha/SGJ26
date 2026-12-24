using System;
using System.Collections.Generic;
using System.IO;

namespace LittlePlanet.PlanetSystem
{
    // One entry per identity, including people who left before the shift ended.
    internal sealed class ShiftStats
    {
        internal sealed class Entry
        {
            internal ulong Id;
            internal double Ice;
            internal int Earned;
        }

        internal const int RowBytes=sizeof(ulong)+sizeof(double)+sizeof(int);
        internal readonly List<Entry> Rows=new();

        internal double Melted(ulong id)
        {
            foreach (var row in Rows) if (row.Id==id) return row.Ice;
            return 0;
        }

        internal void Credit(ulong id,double volume)
        {
            foreach (var row in Rows)
            {
                if (row.Id!=id) continue;
                row.Ice+=volume;
                return;
            }
            Rows.Add(new Entry {Id=id,Ice=volume});
        }

        internal void Settle(int reward)
        {
            Rows.Sort((a,b)=>b.Ice.CompareTo(a.Ice));
            double total=0;
            foreach (var row in Rows) total+=row.Ice;
            if (reward==0) return;

            // Apportion the already rounded shared reward, including the bonus.
            // Largest remainders keep the sum exact even for very small payouts.
            var fractions=new List<(Entry row,double fraction)>();
            int left=reward;
            foreach (var row in Rows)
            {
                double share=total>0 ? reward*row.Ice/total : (double)reward/Rows.Count;
                row.Earned=(int)Math.Floor(share);
                left-=row.Earned;
                fractions.Add((row,share-row.Earned));
            }
            fractions.Sort((a,b)=>b.fraction.CompareTo(a.fraction));
            for (int i=0;i<left;i++) fractions[i].row.Earned++;
        }

        internal void Write(BinaryWriter writer)
        {
            foreach (var row in Rows)
            {
                writer.Write(row.Id);
                writer.Write(row.Ice);
                writer.Write(row.Earned);
            }
        }

        internal static ShiftStats Read(BinaryReader reader,int count,int reward)
        {
            var stats=new ShiftStats();
            var seen=new HashSet<ulong>();
            long sum=0;
            for (int i=0;i<count;i++)
            {
                ulong id=reader.ReadUInt64();
                double ice=reader.ReadDouble();
                int earned=reader.ReadInt32();
                if (!seen.Add(id) || !(ice>=0 && ice<float.MaxValue) || earned<0) return null;
                sum+=earned;
                stats.Rows.Add(new Entry {Id=id,Ice=ice,Earned=earned});
            }
            return sum==reward ? stats : null;
        }
    }
}
