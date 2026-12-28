#if UNITY_EDITOR
using System;
using System.IO;
using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    internal static class ShipResearchTests
    {
        [UnityEditor.MenuItem("Tools/Little Planet/Проверить улучшения корабля")]
        internal static void Run()
        {
            CheckFlight();
            CheckBoard();
            CheckIncome();
            CheckLegacyLab();
            Debug.Log("Улучшения корабля, порядок подсказок, посадочные точки и начисления проверены.");
        }

        private static void Check(bool result,string message)
        {
            if (!result) throw new InvalidOperationException("Ship research: "+message);
        }

        private static byte[] Packet(CrewResearch lab,bool end=false)
        {
            using var stream=new MemoryStream();
            using var writer=new BinaryWriter(stream);
            lab.Write(writer,end);
            Check(stream.Length==CrewResearch.Bytes(end),"lab packet size");
            return stream.ToArray();
        }

        private static bool Receive(CrewResearch lab,byte[] packet,bool end=false)
        {
            using var reader=new BinaryReader(new MemoryStream(packet,false));
            return lab.Read(reader,end) && reader.BaseStream.Position==packet.Length;
        }

        private static CrewResearch Funded()
        {
            var lab=new CrewResearch();
            var packet=Packet(lab);
            BitConverter.GetBytes(10000).CopyTo(packet,0);
            Check(Receive(lab,packet),"test wallet");
            return lab;
        }

        private static void CheckFlight()
        {
            var lab=Funded();
            var guest=new CrewResearch();
            Check(lab.Destination==0 && lab.Value(Research.Navigation)==1 &&
                !lab.CanBuy(Research.Transfer),"one initial landing site");
            for (int rank=0;rank<3;rank++)
            {
                int before=lab.Science, price=60<<rank;
                Check(lab.Price(Research.Navigation)==price && lab.Buy(Research.Navigation,rank) &&
                    !lab.Buy(Research.Navigation,rank) && lab.Science==before-price,"navigation price and replay");
                lab.Destination=(byte)(rank+1);
                Check(lab.Value(Research.Navigation)==rank+2 && Receive(guest,Packet(lab)) &&
                    guest.Destination==lab.Destination,"new landing site");
                if (rank==0)
                {
                    Check(!lab.Buy(Research.Transfer,0),"transfer too early");
                    var bad=Packet(lab);
                    bad[bad.Length-1]=2;
                    Check(!Receive(guest,bad) && guest.Destination==1,"locked site in packet");
                    bad=Packet(lab);
                    bad[sizeof(int)+(int)Research.Transfer]=1;
                    Check(!Receive(guest,bad) && !guest.CanBuy(Research.Transfer),"missing transfer prerequisite");
                }
                if (rank==1)
                    Check(lab.Price(Research.Transfer)==180 && lab.Buy(Research.Transfer,0) &&
                        !lab.Buy(Research.Transfer,1),"single transfer licence");
            }
            Check(!lab.Buy(Research.Navigation,3) && guest.Level(Research.Transfer)==1,"four sites maximum");
            int revision=guest.Revision;
            lab.Destination=0;
            Check(Receive(guest,Packet(lab)) && guest.Destination==0 && guest.Revision>revision,
                "site-only change reaches guest");
        }

        private static void CheckBoard()
        {
            var terminal=StationView.Terminal+StationView.TerminalAngle*Vector3.back;
            using var link=new ExpeditionLink(new ClubTests.Wire{LocalPeerId=1},()=>1);
            link.Tick();
            if (link.Sites.Count<=CrewResearch.TransferNavigation) return;
            link.Arrive();
            ClubTests.Fund(link.Lab,10000);
            void Expect(Research? item)
            {
                var tip=StationScene.SuggestedUpgrade(link);
                Check(tip?.item==item,$"board expected {item}, offered {tip?.item}");
            }
            void Purchase(Research item)
            {
                Expect(item);
                Check(link.PurchaseAt(item,terminal),"terminal purchase "+item);
                // The board only suggests one purchase each time the hub opens.
                link.Go(Stage.Hub);
                link.Arrive();
            }
            void Budget(int science)
            {
                var data=Packet(link.Lab);
                BitConverter.GetBytes(science).CopyTo(data,0);
                Check(Receive(link.Lab,data),"set budget without losing the purchased ranks");
            }

            Purchase(Research.Lance);
            Purchase(Research.Bonus);
            Purchase(Research.Navigation);
            Expect(null); // Save for the water tool.
            link.Lab.RestoreVolume(CrewResearch.WaterThreshold);
            Purchase(Research.Water);
            Purchase(Research.Navigation);
            Purchase(Research.Transfer);
            link.Progress=new PlanetProgress(0,0,CrewResearch.DuoThreshold);
            Budget(link.Lab.Price(Research.Duo)-1);
            Expect(Research.Duration);
            Budget(link.Lab.Price(Research.Duo));
            Expect(Research.Duo);
            link.Progress=default;
            Budget(21);
            Expect(null);
            Budget(22);
            Expect(Research.Sprint);
            Budget(48);
            Expect(Research.Duration);
            Budget(10000);
            int oldDuration=link.Duration;
            Purchase(Research.Duration);
            Purchase(Research.Sprint);
            Check(link.Duration==oldDuration+10 && Mathf.Approximately(link.Lab.SprintFactor,1.12f),
                "first mobility levels affect the next shift");
            Expect(Research.WaterRadius);

            // Manual purchases can put the combined tool before either the
            // flight licence or the first mobility upgrade.
            link.Go(Stage.Menu);
            link.Go(Stage.Hub);
            link.Arrive();
            link.Duration=oldDuration;
            ClubTests.Fund(link.Lab,10000);
            link.Lab.RestoreVolume(CrewResearch.WaterThreshold);
            Check(link.PurchaseAt(Research.Water,terminal),"water before lance");
            link.Go(Stage.Hub);
            link.Arrive();
            Purchase(Research.Lance);
            link.Progress=new PlanetProgress(0,0,CrewResearch.DuoThreshold);
            Purchase(Research.Duo);
            Purchase(Research.Navigation);
            Purchase(Research.Navigation);
            Purchase(Research.Transfer);
            if (PlanetLayout.Active.HasWater)
            {
                link.Progress=new PlanetProgress(1,0,CrewResearch.DuoThreshold);
                Budget(link.Lab.Price(Research.Scanner)-1);
                Expect(null);
                Budget(1000);
                Purchase(Research.Scanner);
            }
            Purchase(Research.Duration);
            Purchase(Research.Sprint);
        }

        private static void CheckIncome()
        {
            var lab=Funded();
            var guest=new CrewResearch();
            var bad=Packet(lab);
            bad[sizeof(int)+(int)Research.GreenRate]=1;
            Check(!lab.Buy(Research.GreenRate,0) && !Receive(guest,bad),"growth contract requires Water");
            Check(lab.Price(Research.ShipIncome)==25 && lab.Price(Research.IceRate)==40 &&
                lab.Price(Research.GreenRate)==40,"income price");
            lab.RestoreVolume(CrewResearch.WaterThreshold);
            Check(lab.Buy(Research.Water,0) && lab.Buy(Research.Bonus,0) &&
                lab.Buy(Research.ShipIncome,0) && lab.Buy(Research.ShipIncome,1) &&
                lab.Buy(Research.IceRate,0) && lab.Buy(Research.GreenRate,0) &&
                lab.Buy(Research.GreenRate,1),"buy unequal rates");

            // 80 × 1.15 + 70 × 1.30 = 183. Team bonus rounds to 37, ship adds 10.
            const int reward=230;
            Check(lab.IceReward(25)==92 && lab.GreenReward(25)==91 &&
                lab.ExpectedScience(25,0)==120 && lab.ExpectedScience(0,25)==119,"single-resource shifts");
            foreach (int crew in new[]{1,2,4})
            {
                var stats=new ShiftStats();
                stats.Credit(1,crew==4 ? 20 : 25);
                stats.CreditGrowth(crew==1 ? 1UL : 2UL,25);
                if (crew==4) { stats.Credit(3,5); stats.Credit(4,0); }
                int before=lab.Science;
                Check(stats.ExpectedScience(lab)==reward,"crew forecast");
                lab.Settle(25,25,lab.TotalMelted+25);
                var packet=Packet(lab,true);
                Check(Receive(guest,packet,true) && guest.Science==before+reward && guest.ShipReward==10 &&
                    guest.BaseReward==193 && guest.BonusReward==37,"host and guest totals");
                packet[packet.Length-sizeof(int)]++;
                Check(!Receive(guest,packet,true) && guest.BonusReward==37,"reject incorrect bonus");

                stats.Settle(reward,lab);
                int sum=0;
                foreach (var row in stats.Rows)
                {
                    double share=(row.Ice*92+row.Grown*91)/(25*183);
                    Check(Math.Abs(row.Earned-reward*share)<1,"contribution weighted by rate");
                    sum+=row.Earned;
                }
                Check(sum==reward && stats.Rows.Count==crew,"one ship payment for the crew");
            }
            int balance=lab.Science;
            lab.Settle(0,0,lab.TotalMelted);
            Check(Receive(guest,Packet(lab,true),true) && guest.Science==balance && guest.ShipReward==0 &&
                guest.BaseReward==0 && guest.BonusReward==0 && lab.ExpectedScience(0,0)==0,"empty shift");
            foreach (var item in new[]{Research.ShipIncome,Research.IceRate,Research.GreenRate})
            {
                for (int i=lab.Level(item);i<4;i++) Check(lab.Buy(item,i),"income rank "+item);
                Check(!lab.Buy(item,4) && lab.Value(item)==(item==Research.ShipIncome ? 20 : 60),"income limit");
            }
        }

        private static void CheckLegacyLab()
        {
            // v2 and v3 have exactly twenty ranks, followed by volume and the globe length.
            var lab=Funded();
            Check(lab.Buy(Research.Navigation,0),"prepare migration");
            lab.Destination=1;
            using var stream=new MemoryStream();
            using var writer=new BinaryWriter(stream);
            writer.Write(71);
            writer.Write(new byte[]{1,0,0, 0,0,0, 0,0,0,1,0,0, 1,0,0,0, 1,0,0,2});
            writer.Write(48f);
            writer.Write(503);
            stream.Position=0;
            using var reader=new BinaryReader(stream);
            Check(lab.Read(reader,false,preShip:true) && lab.Science==71 && lab.TotalMelted==48 &&
                lab.Level(Research.DuoPower)==2 && lab.Destination==0 && lab.Value(Research.Navigation)==1 &&
                lab.ExpectedScience(25,25)==CrewResearch.ResearchYield(25,25) && reader.ReadInt32()==503,
                "legacy inventory, next record and earnings");
        }
    }
}
#endif
