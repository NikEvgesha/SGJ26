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
            internal double Ice, Grown;
            internal double Points;
            internal int Earned;
        }

        internal const int RowBytes=sizeof(ulong)+2*sizeof(double)+sizeof(int);
        internal readonly List<Entry> Rows=new();

        internal double Melted(ulong id)
        {
            foreach (var row in Rows) if (row.Id==id) return row.Ice;
            return 0;
        }

        internal double Grown(ulong id)
        {
            foreach (var row in Rows) if (row.Id==id) return row.Grown;
            return 0;
        }

        private Entry For(ulong id)
        {
            foreach (var row in Rows) if (row.Id==id) return row;
            var added=new Entry{Id=id};
            Rows.Add(added);
            return added;
        }

        internal void Credit(ulong id,double volume) => For(id).Ice+=volume;
        internal void CreditGrowth(ulong id,double kg) => For(id).Grown+=kg;

        private (double ice,double grown) Totals()
        {
            double ice=0,grown=0;
            foreach (var row in Rows) { ice+=row.Ice; grown+=row.Grown; }
            return (ice,grown);
        }

        internal int ExpectedScience(CrewResearch lab)
        {
            var (ice,grown)=Totals();
            return lab.ExpectedScience((float)ice,(float)grown);
        }

        internal void Settle(int reward,CrewResearch lab=null)
        {
            // Rate upgrades affect the relative value of both jobs. Ship income
            // and the team bonus follow those weights, including for departed crew.
            var (ice,grown)=Totals();
            double perMetre=ice>0 ? (lab?.IceReward((float)ice) ?? CrewResearch.IceScience((float)ice))/ice : 0;
            double perKg=grown>0 ? (lab?.GreenReward((float)grown) ?? CrewResearch.GrowthScience((float)grown))/grown : 0;
            foreach (var row in Rows) row.Points=row.Ice*perMetre+row.Grown*perKg;
            Rows.Sort((a,b)=>b.Points.CompareTo(a.Points));
            double total=0;
            foreach (var row in Rows) total+=row.Points;
            if (reward==0 || Rows.Count==0) return;

            // Apportion the already rounded shared reward, including the bonus.
            // Largest remainders keep the sum exact even for very small payouts.
            var fractions=new List<(Entry row,double fraction)>();
            int left=reward;
            foreach (var row in Rows)
            {
                double share=total>0 ? reward*row.Points/total : (double)reward/Rows.Count;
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
                writer.Write(row.Grown);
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
                double ice=reader.ReadDouble(),grown=reader.ReadDouble();
                int earned=reader.ReadInt32();
                if (!seen.Add(id) || !(ice>=0 && ice<float.MaxValue && grown>=0 && grown<float.MaxValue) || earned<0) return null;
                sum+=earned;
                stats.Rows.Add(new Entry {Id=id,Ice=ice,Grown=grown,Earned=earned});
            }
            return sum==reward ? stats : null;
        }
    }
}
