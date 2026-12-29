#if UNITY_EDITOR
using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    // Real ExpeditionLinks over an in-memory transport. No Steam login required.
    internal static class ClubTests
    {
        internal sealed class Wire : ISurfaceLink
        {
            internal Wire Other;
            internal readonly Dictionary<ulong,Wire> Guests=new();
            internal byte[] LastPacket;
            internal bool LastReliable;
            public ulong LobbyId => 77;
            public ulong LocalPeerId { get; set; }
            public bool IsHost => LocalPeerId==1;
            public IReadOnlyCollection<ulong> ConnectedPeers => Other==null?Guests.Keys:new[]{Other.LocalPeerId};
            public event Action<ulong,byte[]> Received;
            public event Action<ulong> PeerClosed;
            internal Wire Reconnect()
            {
                ulong id=Other.LocalPeerId;
                Other=null;
                PeerClosed?.Invoke(id);
                return Other=new Wire{LocalPeerId=id,Other=this};
            }
            public bool Send(byte[] packet,bool reliable)
            {
                LastPacket=packet;
                LastReliable=reliable;
                if (Other!=null) Other.Received?.Invoke(LocalPeerId,packet);
                else foreach (var guest in Guests.Values) guest.Received?.Invoke(LocalPeerId,packet);
                return Other!=null || Guests.Count>0;
            }
            public bool SendTo(ulong peer,byte[] packet,bool reliable)
            {
                if (Other!=null) return Other.LocalPeerId==peer && Send(packet,reliable);
                if (!Guests.TryGetValue(peer,out var guest)) return false;
                guest.Received?.Invoke(LocalPeerId,packet);
                return true;
            }
        }

        private static void Check(bool ok,string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        [UnityEditor.MenuItem("Tools/Little Planet/Проверить игры на корабле")]
        internal static void Run()
        {
            CheckSuitProfiles();
            CheckCrewPackets();
            CheckSeats();
            CheckFullLobby();
            CheckRejoin();
            var board=new Draughts();
            board.Reset();
            Check(board.Moves.Count==7,"opening moves");
            Array.Clear(board.Cells,0,64);
            board.Cells[41]=1; board.Cells[50]=2; board.Cells[45]=2;
            board.Generate(0);
            int turn=0,result=-1;
            Check(!board.Move(41,48,ref turn,ref result),"mandatory capture");
            Check(board.Move(41,59,ref turn,ref result) && board.Cells[59]==3 && board.Forced==59 && turn==0,"mid-turn king");
            Check(board.Move(59,31,ref turn,ref result) && result==0 && board.Cells[45]==0 && board.Taken==0,"flying king chain");
            Check(ClubMatch.Score(Vector2.zero)==50 && ClubMatch.Score(new(0,.03f))==25 &&
                ClubMatch.Score(new(0,.28f))==60 && ClubMatch.Score(new(.46f,0))==12 && ClubMatch.Score(new(.55f,0))==0,"dart rings");
            for (int i=0;i<3;i++) { Pair(i); WatchTable(i); }
            CheckDoors();
            CheckHubPurchases();
            CheckFlightPlan();
            ShipResearchTests.Run();
            CheckFieldTools();
            CheckWorldMigration();
            CheckGardenMap();
            var prior=UnityEngine.Random.state;
            try
            {
                var bot=new ClubMatch(Table.Darts);
                bot.Seats[0]=1; bot.Seats[1]=ClubMatch.Bot;
                for (int i=0;i<10;i++)
                {
                    Check(bot.Play(0,ClubAction.TakeDart,Vector2.zero,0) &&
                        bot.Play(0,ClubAction.Throw,Vector2.zero,.58f),"human turn");
                    for (int frame=0;frame<100;frame++) bot.Tick(.05f);
                    Check(bot.Throws==2*(i+1),"bot return");
                }
                Check(bot.Result>=0 && bot.Points[0]==500,"training end");
            }
            finally { UnityEngine.Random.state=prior; }
            Debug.Log("Club tests passed. Games, doors, outfit and world migration, eight crew poses, reconnect, tools and growth rewards.");
        }

        private static void CheckGardenMap()
        {
            var map=new OrbitalMelt();
            Check(map.Pack()==null && !OrbitalMelt.HasTree(null),"untouched globe");
            // Two adjacent samples straddle longitude 180 at the equator.
            var west=new Vector3(-.002f,0,-1);
            var east=new Vector3(.002f,0,-1);
            map.Mark(west,14,true);
            map.Mark(east,14,false);
            byte[] old=map.Pack();
            Check(old.AsSpan().SequenceEqual(new byte[]{0,128,15,255,129,14}) &&
                OrbitalMelt.Valid(old,0) && !OrbitalMelt.HasTree(old),"legacy globe across seam");
            map.MarkGreen(east,false);
            byte[] grass=map.Pack();
            Check(grass[5]==16 && OrbitalMelt.Valid(grass,0) && !OrbitalMelt.HasTree(grass),"grass without tree");
            map.MarkGreen(east,true);
            map.MarkGreen(east,true);
            map.MarkGreen(east,false);
            map.Mark(east,14,false);
            byte[] bytes=map.Pack();
            Check(bytes.AsSpan().SequenceEqual(new byte[]{0,128,15,255,129,17}) &&
                OrbitalMelt.HasTree(bytes),"single root survives repeated samples");

            var packet=new byte[bytes.Length+5];
            bytes.CopyTo(packet,5);
            Check(OrbitalMelt.Valid(packet,5) && !OrbitalMelt.Valid(packet,0),"five byte globe header");
            Check(!OrbitalMelt.Valid(new byte[]{0,0,16,0,0,17},0) &&
                !OrbitalMelt.Valid(new byte[]{1,0,16,0,0,17},0) &&
                !OrbitalMelt.HasTree(new byte[]{0,0,17,1,0,17}) &&
                !OrbitalMelt.Valid(new byte[]{0,0,0},0) && !OrbitalMelt.Valid(new byte[]{0,0,18},0) &&
                !OrbitalMelt.Valid(bytes,-1) && !OrbitalMelt.Valid(bytes,bytes.Length),"bad globe records");

            var texture=OrbitalMelt.Texture(bytes,out float yaw);
            try
            {
                Check(texture.wrapModeU==TextureWrapMode.Repeat && texture.wrapModeV==TextureWrapMode.Clamp &&
                    Mathf.Abs(Mathf.DeltaAngle(yaw,19.3515625f))<.01f,"tree in focus across longitude seam");
            }
            finally
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(texture);
                else UnityEngine.Object.DestroyImmediate(texture);
            }

            var a=new Wire{LocalPeerId=1};
            var b=new Wire{LocalPeerId=2,Other=a};
            a.Other=b;
            using var host=new ExpeditionLink(a,()=>1);
            using var guest=new ExpeditionLink(b,()=>1);
            host.Tick();
            host.Restore(new WorldSave{Globe=bytes,Shift=1,Duration=30});
            host.Arrive(); host.Tick();
            guest.Arrive(); guest.Tick();
            Check(bytes.AsSpan().SequenceEqual(guest.GlobeMap),"guest sees restored garden");
            using var again=new ExpeditionLink(a.Reconnect(),()=>1);
            host.Tick(); again.Arrive(); again.Tick();
            Check(bytes.AsSpan().SequenceEqual(again.GlobeMap),"rejoin resends garden");
        }

        private static void CheckFullLobby()
        {
            const int count=PlanetSteamSession.PlayerLimit;
            var hub=new Wire{LocalPeerId=1};
            var links=new ExpeditionLink[count];
            var crews=new StationCrew[count];
            var styles=new SuitStyle[count];
            double now=0;
            void Add(int i)
            {
                ulong id=(ulong)i+1;
                var wire=i==0?hub:new Wire{LocalPeerId=id,Other=hub};
                if (i>0) hub.Guests.Add(id,wire);
                links[i]=new ExpeditionLink(wire,()=>now);
                crews[i]=new StationCrew(links[i],null);
                crews[i].Visible(false);
                if (i==0) { styles[i]=SuitStyle.Current; return; }
                styles[i].Choose(0,i);
                styles[i].Choose(3,SuitStyle.First(3)+i%SuitStyle.Count(3));
                styles[i].TintRgb(1,4,(uint)(0x10ef00+i));
            }
            void Send(int i,uint seq)
            {
                // One process has just one local profile. Inject each guest's
                // own snapshot at the same point as StationCrew.Tick.
                using var stream=new MemoryStream();
                using var w=new BinaryWriter(stream);
                var p=new StationCrew.DeckPose{eye=new Vector3(-i,1.53f,0),style=styles[i]};
                StationCrew.WritePacket(w,seq,links[i].LocalPeerId,p,null);
                Check(links[i].Send(stream.ToArray(),true),"guest appearance sent");
            }
            void Verify(int size)
            {
                hub.LastReliable=false;
                crews[0].Tick(StationView.Hatch,0,0);
                Check(hub.LastReliable,"appearance relayed immediately");
                for (int i=0;i<size;i++)
                    for (int j=0;j<size;j++)
                        if (i!=j)
                            Check(crews[i].TryStyle(links[j].LocalPeerId,out var seen) && seen.Same(styles[j]),
                                $"crew member {i+1} sees {j+1}");
            }
            try
            {
                int late=count-1;
                for (int i=0;i<late;i++) Add(i);
                links[0].Tick(); links[0].Arrive(); links[0].Tick();
                for (int i=1;i<late;i++)
                {
                    links[i].Arrive(); links[i].Tick(); Send(i,1);
                }
                Verify(late);
                Add(late);
                now+=1;
                links[0].Tick();
                links[late].Arrive(); links[late].Tick(); Send(late,1);
                Verify(count);
                styles[1].TintRgb(1,4,0);
                Send(1,2);
                Verify(count);
                styles[late].TintRgb(0,3,0x425971);
                Send(late,2);
                Verify(count);
            }
            finally
            {
                foreach (var crew in crews) crew?.Dispose();
                foreach (var link in links) link?.Dispose();
            }
        }

        private static void CheckRejoin()
        {
            var a=new Wire{LocalPeerId=1};
            var b=new Wire{LocalPeerId=2,Other=a};
            a.Other=b;
            using var host=new ExpeditionLink(a,()=>1);
            using var guest=new ExpeditionLink(b,()=>1);
            host.Tick(); host.Arrive(); host.Tick(); guest.Arrive(); guest.Tick();
            using var crew=new StationCrew(host,null);
            var p=new StationCrew.DeckPose{eye=StationView.Hatch};
            p.style.TintRgb(0,0,0x102030);
            void Send(ExpeditionLink peer,uint seq)
            {
                using var stream=new MemoryStream();
                using var w=new BinaryWriter(stream);
                StationCrew.WritePacket(w,seq,2,p,null);
                Check(peer.Send(stream.ToArray(),true),"pose sent");
            }
            Send(guest,90);
            Check(crew.TryStyle(2,out var first) && first.Same(p.style),"first style");
            Check(guest.SetAboard(true,p.eye),"guest aboard"); guest.Tick();
            Check(host.IsPassenger(2),"replicated seat");
            // No polling frame between the two connections for this Steam ID.
            using var again=new ExpeditionLink(a.Reconnect(),()=>1);
            Check(!crew.TryStyle(2,out _) && !host.IsPassenger(2) && host.ConnectedPeers.Count==0,"old connection forgotten");
            host.Tick(); again.Arrive(); again.Tick();
            p.style.ToggleBody();
            Send(again,1);
            Check(crew.TryStyle(2,out var next) && !next.Same(first) &&
                next.Rgb(0,0)==first.Rgb(0,0),"fresh sequence with identical dyes");
            Check(again.SetAboard(true,p.eye) && host.SetAboard(true,p.eye),"rejoin seats");
            again.Tick();
            host.Go(Stage.Planet); host.Arrive(); host.Tick(); again.Arrive();
            again.ConfirmLanding(); again.Tick();
            Check(host.LandingCount==1,"original landing acknowledged");
            using var fresh=new ExpeditionLink(a.Reconnect(),()=>1);
            host.ConfirmLanding(); host.Tick();
            Check(!host.Running && host.LandingCount==1 && host.ConnectedPeers.Count==0,"wait for a fresh landing");
            fresh.Arrive(); fresh.ConfirmLanding(); fresh.Tick(); host.Tick();
            Check(host.Running && fresh.Running,"resume after fresh landing");
        }

        private static void CheckSuitProfiles()
        {
            string root="CheckSuit."+Guid.NewGuid().ToString("N")+".";
            try
            {
                var v1=new byte[17];
                v1[0]=31; v1[4]=4; v1[7]=20; v1[10]=7; v1[16]=19;
                PlayerPrefs.SetInt(root+"v1Items",0xfb);
                PlayerPrefs.SetString(root+"v10",Convert.ToBase64String(v1));
                PlayerPrefs.SetString(root+"v11",Convert.ToBase64String(v1));
                PlayerPrefs.SetString(root+"v12","broken");
                var pending=new SuitStyle.Profile(root,0,false);
                Check(!pending.Saved(0) && !PlayerPrefs.HasKey(root+"v1Owner"),"pending Steam login does not claim v1");
                var p=new SuitStyle.Profile(root,1);
                var old=p.Load(0);
                Check(old.Male && old.Item(0)==3 && old.Item(1)==9 && old.Item(2)==14 && old.Item(3)==17,"v1 ids");
                Check(old.Swatch(0,3)==4 && old.Swatch(1,4)==20 && old.Swatch(2,4)==19 &&
                    old.Swatch(3,3)==7 && p.Balance==950,"v1 dyes and purchases");
                Check(p.Load(1).Same(old) && !p.Saved(2),"v1 presets");
                var preview=old;
                preview.Choose(0,2);
                preview.TintRgb(0,0,0);
                preview.TintRgb(1,2,0x09edbe);
                Check(p.Price(preview)==300 && p.Load(0).Same(old) && p.Balance==950,"preview does not spend");
                for (int i=1;i<=SuitStyle.Presets;i++)
                {
                    preview.Tint(2,2,i);
                    Check(p.Save(i,preview) && p.Load(0).Same(old) && p.Balance==950,"save preset only");
                }
                var other=new SuitStyle.Profile(root,2);
                Check(!other.Saved(0) && !other.Saved(1) && other.Balance==2400 &&
                      !other.Save(0,preview),"isolated identities");
                Check(p.Save(0,preview) && p.Balance==650 && p.Price(preview)==0,"single charge");
                p=new SuitStyle.Profile(root,1);
                Check(p.Load(0).Same(preview) && p.Balance==650 && p.Load(0).Swatch(0,0)==255 &&
                      p.Load(0).Rgb(0,0)==0 && p.Load(0).Rgb(1,2)==0x09edbe,"profile restored");
                for (int i=1;i<=SuitStyle.Presets;i++)
                    Check(p.Load(i).Swatch(2,2)==i,"distinct saved preset");
                // Generation 8 holds the purchase. A broken write must never
                // load its debit without its corresponding equipped style.
                PlayerPrefs.SetString(root+"v2.1.0","incomplete");
                p=new SuitStyle.Profile(root,1);
                Check(p.Load(0).Same(old) && p.Balance==950 && p.Saved(6),"previous generation fallback");
            }
            finally
            {
                foreach (var key in new[]{"v1Owner","v1Items","v10","v11","v12","v2.1.0","v2.1.1","v2.2.0","v2.2.1"})
                    PlayerPrefs.DeleteKey(root+key);
                PlayerPrefs.Save();
            }
        }

        private static void CheckCrewPackets()
        {
            var lab=new CrewResearch();
            var deck=new Dictionary<ulong,StationCrew.DeckPose>();
            var ground=new Dictionary<ulong,SurfacePose>();
            var onDeck=new Dictionary<ulong,StationCrew.DeckPose>();
            var onGround=new Dictionary<ulong,SurfacePose>();
            using var stream=new MemoryStream();
            using var w=new BinaryWriter(stream);
            var lead=new StationCrew.DeckPose{eye=new Vector3(0,1.53f,0)};
            var pilot=new SurfacePose{up=Vector3.up,look=Vector3.forward,height=100};
            for (int i=1;i<PlanetSteamSession.PlayerLimit;i++)
            {
                var style=new SuitStyle();
                if (i%2==1) style.ToggleBody();
                for (int slot=0;slot<4;slot++)
                {
                    style.Choose(slot,SuitStyle.First(slot)+i%SuitStyle.Count(slot));
                    for (int j=0;j<SuitStyle.Zones[style.Item(slot)].Length;j++)
                        style.TintRgb(slot,j,(uint)((i<<16)|(slot<<8)|j));
                }
                var p=lead;
                var q=pilot;
                p.style=q.style=style;
                ulong id=(ulong)i+1;
                stream.SetLength(0);
                StationCrew.WritePacket(w,1,id,p,null);
                Check(StationCrew.TryReadPacket(stream.ToArray(),id,true,0,onDeck,out _) &&
                    onDeck[id].style.Same(style),"deck guest");
                deck[id]=onDeck[id];
                stream.SetLength(0);
                SurfaceNetwork.WritePoses(w,1,id,q,null);
                Check(SurfaceNetwork.TryReadPoses(stream.ToArray(),id,true,0,100,lab,onGround,out _) &&
                    onGround[id].style.Same(style),"surface guest");
                ground[id]=onGround[id];
            }
            stream.SetLength(0);
            StationCrew.WritePacket(w,2,1,lead,deck);
            byte[] hub=stream.ToArray();
            stream.SetLength(0);
            SurfaceNetwork.WritePoses(w,2,1,pilot,ground);
            byte[] planet=stream.ToArray();
            bool Hub(uint seq)=>StationCrew.TryReadPacket(hub,1,false,seq,onDeck,out _);
            bool Planet(uint seq)=>SurfaceNetwork.TryReadPoses(planet,1,false,seq,100,lab,onGround,out _);
            Check(hub.Length<800 && planet.Length<900 && Hub(0) && Planet(0) &&
                onDeck.Count==8 && onGround.Count==8,"eight crew on late join");
            foreach (var pair in deck)
                Check(onDeck[pair.Key].style.Same(pair.Value.style) &&
                    onGround[pair.Key].style.Same(pair.Value.style),"crew dye relay");
            Check(!Hub(2) && !Planet(2) && Hub(0) && Planet(0),"stale and reconnect");
            // A malformed selector in the first row and missing data in the last row.
            hub[31]=planet[44]=0x38;
            Check(!Hub(0) && !Planet(0),"invalid suit index");
            hub[31]=planet[44]=0;
            Array.Resize(ref hub,hub.Length-1);
            Array.Resize(ref planet,planet.Length-1);
            Check(!Hub(0) && !Planet(0),"truncated custom colour");
            CheckToolPackets(pilot);
        }

        private static void CheckToolPackets(SurfacePose pilot)
        {
            double now=0;
            var a=new Wire{LocalPeerId=1};
            using var host=new ExpeditionLink(a,()=>now);
            host.Tick(); host.Arrive();
            using var stream=new MemoryStream();
            using var w=new BinaryWriter(stream);
            var received=new Dictionary<ulong,SurfacePose>();
            SurfaceNetwork.WritePoses(w,1,2,pilot,null);
            var command=stream.ToArray();
            void ValidateFlags(bool unlocked)
            {
                const int flags=5+7*sizeof(float);
                for (int i=0;i<=255;i++)
                {
                    command[flags]=(byte)i;
                    // Only Duo has a mode flag. Water always irrigates.
                    bool expected=i<2 || unlocked && (i<8 || i==14 || i==15);
                    bool ok=SurfaceNetwork.TryReadPoses(command,2,true,0,100,host.Lab,received,out _);
                    Check(ok==expected,"tool flags "+i);
                    if (ok) Check(received[2].watering==(i==4 || i==5 || i>=14) &&
                        received[2].firing==((i&1)!=0),"decoded watering and trigger");
                }
            }
            ValidateFlags(false);
            var equipment=new[]{Research.Lance,Research.Water,Research.Duo,Research.DuoReach};
            const int remainder=17;
            int budget=remainder;
            foreach (var item in equipment) budget+=host.Lab.Price(item);
            Fund(host.Lab,budget);
            host.Lab.RestoreVolume(CrewResearch.WaterThreshold);
            host.Progress=new PlanetProgress(0,0,CrewResearch.DuoThreshold);
            var screen=StationView.Terminal+StationView.TerminalAngle*Vector3.back;
            foreach (var item in equipment)
                Check(host.PurchaseAt(item,screen),"prepare tool for late join");
            ValidateFlags(true);
            Check(host.SetAboard(true,StationView.Hatch),"solo launch");
            host.Go(Stage.Planet); host.Arrive(); host.ConfirmLanding(); host.Tick();

            // Two clients join an already running shift. One changes the
            // nozzle while holding the trigger, the other watches the relay.
            a.Guests[2]=new Wire{LocalPeerId=2,Other=a};
            a.Guests[3]=new Wire{LocalPeerId=3,Other=a};
            using var guest=new ExpeditionLink(a.Guests[2],()=>now);
            using var observer=new ExpeditionLink(a.Guests[3],()=>now);
            now++;
            host.Tick(); guest.Arrive(); guest.Tick(); observer.Arrive(); observer.Tick();
            Check(guest.Running && observer.Running && guest.Lab.HasDuo &&
                  observer.Lab.TotalMelted==CrewResearch.WaterThreshold &&
                  guest.Lab.Science==remainder && observer.Lab.Rank(FieldTool.Duo)==1,"late tool progress");
            var relayed=new Dictionary<ulong,SurfacePose>();
            uint lastInput=0,lastView=0;
            host.Received+=(sender,data)=>{
                Check(SurfaceNetwork.TryReadPoses(data,sender,true,lastInput,100,host.Lab,received,out uint seq),"guest input");
                lastInput=seq;
            };
            observer.Received+=(sender,data)=>{
                Check(SurfaceNetwork.TryReadPoses(data,sender,false,lastView,100,observer.Lab,relayed,out uint seq),"crew relay");
                lastView=seq;
            };
            pilot.tool=FieldTool.Duo;
            pilot.rank=3;
            pilot.firing=true;
            for (uint i=1;i<=3;i++)
            {
                pilot.watering=i==2;
                stream.SetLength(0);
                SurfaceNetwork.WritePoses(w,i,2,pilot,null);
                Check(guest.Send(stream.ToArray(),false) && lastInput==i,"mode command delivered");
                stream.SetLength(0);
                SurfaceNetwork.WritePoses(w,i,1,pilot,received);
                Check(host.Send(stream.ToArray(),false) && lastView==i,"mode change relayed");
                var seen=relayed[2];
                Check(seen.tool==FieldTool.Duo && seen.watering==pilot.watering &&
                    seen.firing && seen.rank==1,"guest mode and shared rank");
            }
            host.Stats.CreditGrowth(2,3.25);
            now++;
            host.Tick();
            Check(observer.Stats.Grown(2)==3.25 && guest.Stats.Grown(2)==3.25,"live irrigation contribution");
            CheckLandingQueue();
        }

        private static void CheckLandingQueue()
        {
            var peer=new SurfaceNetwork.Outbox();
            var soil=new int[12];
            for (int i=0;i<soil.Length;i++) soil[i]=~i;
            peer.Include(new[]{0,1,2,3});
            peer.Include(soil);
            peer.BeginVisit(1);
            Check(!peer.CoversLanding(8) && peer.first,"initial snapshot needs two batches");
            // A stalled send must not advance the snapshot or drop the header.
            peer.BeginVisit(1);
            Check(peer.queue.Count==16 && peer.first && peer.syncedVisit==null,"retry initial snapshot");
            peer.Sent(8);
            peer.Include(soil);
            peer.BeginVisit(1);
            Check(!peer.first && peer.queue.Count==12 && !peer.CoversLanding(7) &&
                peer.CoversLanding(8),"landing fence before live growth");
            peer.Sent(8);
            Check(peer.syncedVisit==1 && peer.queue.Count==4,"landing despite pending growth");
            peer.Include(soil);
            peer.BeginVisit(2);
            Check(!peer.CoversLanding(8),"next visit must include pending growth");
            peer.Sent(8);
            Check(peer.syncedVisit==1 && peer.CoversLanding(4),"old visit cannot confirm new landing");
            peer.Sent(4);
            peer.BeginVisit(3);
            Check(peer.pending.Count==0 && peer.CoversLanding(0),"empty landing fence");
            peer.Sent(0);
            Check(peer.syncedVisit==3,"empty fence delivered");
        }

        internal static void Fund(CrewResearch lab,int balance)
        {
            using var wallet=new MemoryStream(new byte[CrewResearch.Bytes(false)]);
            new BinaryWriter(wallet).Write(balance);
            wallet.Position=0;
            Check(lab.Read(new BinaryReader(wallet),false),"test wallet");
        }

        private static void CheckFieldTools()
        {
            var lab=new CrewResearch();
            Check(lab.Science==0 && lab.HasTool(FieldTool.Burner) && lab.DefaultTool==FieldTool.Burner &&
                !lab.HasLance && !lab.HasWater && !lab.HasDuo,"free burner with empty wallet");
            Fund(lab,lab.Price(Research.Water)-1);
            lab.RestoreVolume(CrewResearch.WaterThreshold);
            Check(!lab.Buy(Research.Water,0),"water needs the full price");
            var duoStats=new[]{Research.DuoRadius,Research.DuoReach,Research.DuoPower};
            int budget=lab.Price(Research.Water)+lab.Price(Research.Lance)+lab.Price(Research.Duo)+
                lab.Price(Research.LanceReach)+lab.Price(Research.WaterPower)+lab.Price(Research.WaterRadius);
            foreach (var stat in duoStats) budget+=lab.Price(stat)*((1<<CrewResearch.Limit(stat))-1);
            Fund(lab,budget);
            lab.RestoreVolume(CrewResearch.WaterThreshold-.527f);
            Check(FieldGuide.Need(lab,FieldTool.Water).Contains("0,53"),"remaining ice displayed");
            Check(FieldGuide.Cycle(lab,FieldTool.Burner,1)==FieldTool.Burner,"scroll past locked tools");
            lab.RestoreVolume(CrewResearch.WaterThreshold-.001f);
            float kg=CrewResearch.DuoThreshold;
            Check(!lab.CanBuy(Research.Water,kg) && !lab.CanBuy(Research.WaterPower) &&
                !lab.CanBuy((Research)255) && !lab.HasTool((FieldTool)255),"reject premature and unknown tools");
            lab.RestoreVolume(CrewResearch.WaterThreshold);
            Check(lab.Buy(Research.Water,0) && !lab.Buy(Research.Water,0) && lab.HasWater &&
                lab.DefaultTool==FieldTool.Burner,"water at exact threshold on dry land");
            Check(FieldGuide.Cycle(lab,FieldTool.Burner,1)==FieldTool.Water &&
                FieldGuide.Cycle(lab,FieldTool.Burner,-1)==FieldTool.Water,"cycle over non-adjacent slots");
            Check(!lab.CanBuy(Research.Duo,kg) && !lab.CanBuy(Research.DuoRadius,kg),"both channels required");
            Check(lab.Buy(Research.Lance,0) && lab.DefaultTool==FieldTool.Lance,"lance default");
            lab.RestoreVolume(CrewResearch.WaterThreshold+kg+1);
            Check(!lab.CanBuy(Research.Duo) && !lab.Buy(Research.Duo,0,kg-.001f) &&
                FieldGuide.Need(lab,FieldTool.Duo,kg-.527f).Contains("0,53 кг"),"extra ice cannot replace biomass");
            lab.RestoreVolume(CrewResearch.WaterThreshold);
            Check(lab.Buy(Research.LanceReach,0) && lab.Buy(Research.WaterPower,0) &&
                lab.Buy(Research.Duo,0,kg) && lab.DefaultTool==FieldTool.Duo,"dual tool at exact biomass");
            Check(lab.Tool(FieldTool.Duo).Reach==lab.Tool(FieldTool.Lance).Reach &&
                lab.Tool(FieldTool.Duo,true).Power==lab.Tool(FieldTool.Water).Power,"both upgrades carried over");
            Check(lab.Buy(Research.WaterRadius,0) &&
                lab.Tool(FieldTool.Duo,true).Radius==lab.Tool(FieldTool.Water).Radius,"later upgrades carried over");
            foreach (var stat in duoStats)
            {
                int rank=lab.Rank(FieldTool.Duo);
                for (int i=0;i<CrewResearch.Limit(stat);i++)
                {
                    int price=lab.Price(stat), balance=lab.Science;
                    Check(lab.Buy(stat,i) && !lab.Buy(stat,i) && lab.Science==balance-price &&
                        lab.Price(stat)==2*price && lab.Level(stat)==i+1 && lab.Rank(FieldTool.Duo)==rank+1,
                        "dual upgrade price, level and rank");
                }
                Check(!lab.CanBuy(stat),"dual upgrade cap");
            }
            Check(lab.Science==0,"exact budget for licences and upgrades");
            foreach (bool water in new[]{false,true})
            {
                var tool=lab.Tool(FieldTool.Duo,water);
                var source=lab.Tool(water ? FieldTool.Water : FieldTool.Lance);
                Check(tool.Radius>source.Radius && tool.Reach>source.Reach && tool.Power>source.Power &&
                    Mathf.Approximately(tool.Power,lab.Value(Research.DuoPower,water:water)/100),
                    $"duo ({water}) {tool.Radius}/{tool.Reach}/{tool.Power} vs {source.Radius}/{source.Reach}/{source.Power}");
            }

            CheckScienceShares();
            CheckShoppingRoute();
        }

        private static void CheckShoppingRoute()
        {
            var lab=new CrewResearch();
            float biomass=0;
            Research? Advice()=>lab.Recommended(biomass);
            void Grow(float kg)
            {
                lab.Settle(0,kg,lab.TotalMelted);
                biomass+=kg;
            }
            void Expect(Research item)
            {
                Check(Advice()==item && lab.Buy(item,lab.Level(item),biomass),"board offer "+item);
            }

            Check(!Advice().HasValue,"no offer with empty wallet");
            lab.Settle(4,0,4);
            Check(lab.Science==32,"starter shift");
            Expect(Research.BurnerRadius);
            Check(!Advice().HasValue,"save for lance");
            lab.Settle(25,0,29);
            Expect(Research.Lance);
            lab.Settle(36,0,65);
            Expect(Research.Bonus);
            lab.Settle(36,0,101);
            Expect(Research.LanceRadius);
            lab.Settle(100,0,201);
            Expect(Research.Water);
            Grow(16);
            Expect(Research.WaterRadius);
            Grow(25);
            Expect(Research.Bonus);
            lab.Settle(1681,0,1882);
            Check(!Advice().HasValue,"science cannot replace planting");
            Grow(CrewResearch.DuoThreshold-biomass);
            Expect(Research.Duo);
            Check(lab.SurveyUpgrade(false)==Research.DuoRadius &&
                lab.SurveyUpgrade(true)==Research.Scanner,"prioritise water survey when available");
        }

        private static void CheckScienceShares()
        {
            Check(CrewResearch.IceScience(0)==0 && CrewResearch.GrowthScience(0)==0,"no reward for idle shift");
            Check(CrewResearch.IceScience(.00001f)==1 && CrewResearch.GrowthScience(.00001f)==1 &&
                CrewResearch.ResearchYield(.00001f,.00001f)==2,
                "each nonzero resource rounds to at least one");
            var lab=new CrewResearch();
            Fund(lab,lab.Price(Research.Bonus));
            Check(lab.Buy(Research.Bonus,0),"purchase team bonus");
            const float ice=12, kg=36;
            int thaw=CrewResearch.IceScience(ice), green=CrewResearch.GrowthScience(kg);
            int basic=thaw+green, reward=basic+lab.Bonus(basic);
            Check(CrewResearch.ResearchYield(ice,kg)==basic &&
                lab.Bonus(basic)==Mathf.RoundToInt(basic*(lab.BonusPercent/100f)),"bonus after adding resources");
            foreach (int n in new[]{1,2,4})
            {
                var stats=new ShiftStats();
                stats.Credit(1,n==4 ? ice*.75 : ice);
                stats.CreditGrowth(n==1 ? 1UL : 2UL,n==4 ? kg*.75 : kg);
                if (n==4)
                {
                    stats.Credit(3,ice*.25);
                    stats.CreditGrowth(4,kg*.25);
                }
                Check(stats.ExpectedScience(lab)==reward,"pool resources before rounding for "+n);
                stats.Settle(reward);
                using var stream=new MemoryStream();
                stats.Write(new BinaryWriter(stream));
                stream.Position=0;
                var guest=ShiftStats.Read(new BinaryReader(stream),n,reward);
                Check(guest!=null && guest.Rows.Count==n && stream.Length==n*ShiftStats.RowBytes,"reward packet");
                int sum=0;
                foreach (var row in guest.Rows)
                {
                    double share=(thaw*row.Ice/ice+green*row.Grown/kg)/basic;
                    Check(Math.Abs(row.Earned-reward*share)<1,"science-weighted contribution with team bonus");
                    sum+=row.Earned;
                }
                Check(sum==reward,"rounding preserves shared reward for "+n);
            }
            var harvest=new ShiftStats();
            harvest.CreditGrowth(1,kg);
            harvest.Credit(2,0);
            int growthReward=green+lab.Bonus(green);
            Check(harvest.ExpectedScience(lab)==growthReward,"idle late arrival does not reduce forecast");
            harvest.Settle(growthReward);
            Check(harvest.Rows[0].Id==1 && harvest.Rows[0].Earned==growthReward &&
                harvest.Rows[1].Earned==0,"no free share for late arrival");
        }

        private static void CheckWorldMigration()
        {
            // Synthetic checkpoint in an isolated directory, never the player's own slot.
            string previous=WorldSave.Folder;
            string folder=Path.Combine(Application.temporaryCachePath,"Research-"+Guid.NewGuid().ToString("N"));
            string path=Path.Combine(folder,PlanetLayout.Active.Revision+".world");
            Directory.CreateDirectory(folder);
            try
            {
                WorldSave.Folder=folder;
                // Write the historical bytes directly. Using today's lab writer
                // here would silently migrate the fixture along with the reader.
                void Checkpoint(int version,double volume,int science,byte[] levels)
                {
                    using var ice=new MemoryStream();
                    using var header=new BinaryWriter(ice);
                    header.Write(123); header.Write(456); header.Write(volume);
                    var data=ice.ToArray();
                    using var w=new BinaryWriter(File.Create(path));
                    w.Write(version); w.Write(PlanetLayout.Active.Revision);
                    w.Write(3); w.Write(40);
                    w.Write(.0001f); w.Write(0f); w.Write(0f);
                    w.Write(science);
                    w.Write(levels);
                    if (version==2) w.Write((float)volume);
                    w.Write(0); // No globe map.
                    w.Write(data.Length); w.Write(Hash128.Compute(data).ToString()); w.Write(data);
                }
                var prices=new CrewResearch();
                int duoPrice=prices.Price(Research.Duo), budget=prices.Price(Research.Water)+duoPrice;
                float removed=CrewResearch.WaterThreshold+.125f;
                Checkpoint(1,removed,budget,new byte[]{1,0,0,2,0,0,1,0,0,1,0,0});
                var old=WorldSave.Load(out bool backup);
                Check(!backup && old!=null && old.Shift==3 && old.Duration==40 && old.Lab.Science==budget &&
                      old.Lab.TotalMelted==removed && old.Lab.Level(Research.LanceRadius)==2 &&
                      !old.Lab.HasWater && !old.Lab.HasDuo,"v1 data preserved");
                var a=new Wire{LocalPeerId=1};
                var b=new Wire{LocalPeerId=2,Other=a};
                a.Other=b;
                double now=1;
                using var host=new ExpeditionLink(a,()=>now);
                using var guest=new ExpeditionLink(b,()=>now);
                host.Tick(); host.Restore(old); host.Arrive(); host.Tick(); guest.Arrive(); guest.Tick();
                var screen=StationView.Terminal+StationView.TerminalAngle*Vector3.back;
                Check(guest.Lab.TotalMelted==removed && !guest.CanPurchase(Research.Scanner) &&
                    guest.PurchaseAt(Research.Water,screen),"shared volume, independent of ocean");
                b.Send(b.LastPacket,true);
                host.Tick();
                Check(host.Lab.HasWater && guest.Lab.Science==duoPrice && !guest.CanPurchase(Research.Duo),
                    "host charges only once and still requires biomass");
                var fertile=new PlanetProgress(host.Progress.Melted,0,CrewResearch.DuoThreshold);
                guest.Progress=fertile;
                Check(guest.PurchaseAt(Research.Duo,screen) && !host.Lab.HasDuo && host.Lab.Science==duoPrice,
                    "guest-only biomass cannot unlock Duo");
                guest.Progress=host.Progress;
                host.Progress=fertile;
                now++;
                host.Tick();
                Check(guest.Progress.BiomassKg==CrewResearch.DuoThreshold && guest.PurchaseAt(Research.Duo,screen),
                    "host biomass unlocks purchase for the crew");
                host.Tick();
                Check(guest.Lab.HasDuo && guest.Lab.Science==0 &&
                    guest.Purchases==(HubPurchase.Water|HubPurchase.Duo),"shared unlock and balance");
                WorldSave.Store(host,old.Ice);
                var current=WorldSave.Load(out backup);
                Check(!backup && current!=null && current.Lab.HasWater && current.Lab.HasDuo &&
                    current.Lab.TotalMelted==removed && current.Lab.Science==0 &&
                    current.Progress.BiomassKg==CrewResearch.DuoThreshold &&
                    current.Ice.AsSpan().SequenceEqual(old.Ice),"v2 round trip");
                File.Delete(path);
                var recovered=WorldSave.Load(out backup);
                Check(backup && recovered!=null && recovered.Lab.Science==budget && !recovered.Lab.HasWater,"v1 backup");

                // These volumes are the original v2 licence thresholds. Both
                // worlds predate the biomass requirement, and have zero growth.
                foreach (bool duo in new[]{false,true})
                {
                    var upgrade=duo ? Research.DuoReach : Research.WaterReach;
                    var tool=duo ? FieldTool.Duo : FieldTool.Water;
                    var levels=new byte[]{1,0,0,2,0,0,1,0,0,1,0,0, 1,1,0,0, 0,0,0,0};
                    if (duo) levels[16]=levels[17]=1;
                    int reserve=duo ? 0 : duoPrice;
                    Checkpoint(2,duo ? 20 : 8,prices.Price(upgrade)+reserve,levels);
                    var legacy=WorldSave.Load(out backup);
                    Check(!backup && legacy!=null && legacy.Progress.BiomassKg==0 &&
                        legacy.Lab.HasWater && legacy.Lab.HasDuo==duo && legacy.Lab.Rank(tool)==1,
                        "grandfathered v2 licence and rank");
                    host.Go(Stage.Hub);
                    host.Restore(legacy); host.Arrive(); host.Tick(); guest.Arrive(); guest.Tick();
                    Check(guest.Progress.BiomassKg==0 && guest.Lab.HasTool(tool) && guest.PurchaseAt(upgrade,screen),
                        "guest can upgrade grandfathered licence");
                    host.Tick();
                    Check(guest.Lab.Level(upgrade)==1 && guest.Lab.Science==reserve,"legacy upgrade synchronised");
                    if (!duo) Check(!guest.CanPurchase(Research.Duo) && guest.Lab.CanBuy(Research.Duo,CrewResearch.DuoThreshold),
                        "retained water licence counts for a new Duo purchase");
                    WorldSave.Store(host,legacy.Ice);
                    var saved=WorldSave.Load(out backup);
                    Check(!backup && saved!=null && saved.Lab.HasTool(tool) && saved.Lab.Level(upgrade)==1 &&
                        saved.Progress.BiomassKg==0,"legacy tools survive another save");
                }
            }
            finally
            {
                WorldSave.Folder=previous;
                File.Delete(path); File.Delete(path+".bak"); File.Delete(path+".tmp");
                Directory.Delete(folder);
            }
        }

        private static void CheckFlightPlan()
        {
            double time=1;
            var a=new Wire {LocalPeerId=1};
            var b=new Wire {LocalPeerId=2,Other=a};
            a.Other=b;
            using var host=new ExpeditionLink(a,()=>time);
            using var guest=new ExpeditionLink(b,()=>time);
            host.Tick();
            if (host.Sites.Count<3) return; // workshop layout without a full route
            Fund(host.Lab,1200);
            host.Arrive(); host.Tick(); guest.Arrive(); guest.Tick();
            var screen=StationView.Terminal+StationView.TerminalAngle*Vector3.back;
            Check(host.OpenSites==1 && !host.CanPurchase(Research.Transfer) &&
                  host.PurchaseAt(Research.Navigation,screen) && host.OpenSites==2 &&
                  !host.CanPurchase(Research.Transfer) && !host.SelectLanding(1),"one new zone per rank");
            Check(host.PurchaseAt(Research.Navigation,screen) && host.PurchaseAt(Research.Transfer,screen),
                "buy transfer after two routes");
            Check(host.SetAboard(true,StationView.Hatch) && !host.SelectLanding(3) && !host.SelectLanding(-1) &&
                  host.SelectLanding(1),"host plans unlocked destination aboard");
            host.Tick();
            Check(guest.SetAboard(true,StationView.Hatch) && !guest.SelectLanding(2) && guest.LandingIndex==1,
                "same landing for guest");
            guest.Tick();
            Check(host.CanLaunch,"crew ready");
            host.Go(Stage.Planet);
            host.Arrive(); host.ConfirmLanding(); host.Tick(); guest.Arrive(); guest.ConfirmLanding();
            guest.Tick(); host.Tick();
            Check(guest.Running && !host.SelectLanding(0) && !host.PlotCourse(1) && !guest.PlotCourse(2) &&
                  !host.PlotCourse(3) && host.PlotCourse(2) && !host.Transfer(1),"no solo departure in multiplayer");
            host.Tick();
            Check(guest.Course==2 && !guest.Transfer(2),"host announces route");
            int packets=0;
            host.Received+=(id,data)=>packets++;
            guest.Send(new byte[]{1},false);
            var old=b.LastPacket;
            int wallet=host.Lab.Science;
            time+=6;
            var stats=host.Stats;
            Check(host.Transfer(2) && host.Stats==stats && !host.Transfer(2) && !host.PlotCourse(0),"single hop");
            host.Tick();
            b.Send(old,false);
            guest.Send(new byte[]{2},false);
            Check(packets==2 && guest.Transferred && guest.LandingIndex==2 && guest.Course<0 &&
                  guest.Shift==1 && guest.Remaining==24 && guest.Lab.Science==wallet,"relocation and stale poses");
            host.Progress=new PlanetProgress(IceOcean.UnlockFraction,1.5f,48);
            time+=24; host.Tick();
            Check(guest.Target==Stage.End && guest.Lab.Science==wallet,"no second payout or idle income");
            Check(guest.Progress.Melted==IceOcean.UnlockFraction && guest.Progress.HasWater==PlanetLayout.Active.HasWater &&
                guest.Progress.BiomassKg==48 && guest.Progress.Atmosphere==1.5f,"final progress before late terrain data");
            host.Go(Stage.Hub); host.Arrive(); host.Tick(); guest.Arrive();
            Check(!host.Transferred && !guest.Transferred && guest.LandingIndex==2,"last route persists");
            Check(host.SetAboard(true,StationView.Hatch) && guest.SetAboard(true,StationView.Hatch),"reboard");
            guest.Tick(); host.Go(Stage.Planet);
            host.Arrive(); host.ConfirmLanding(); host.Tick(); guest.Arrive(); guest.ConfirmLanding();
            guest.Tick(); host.Tick();
            time+=28;
            Check(host.PlotCourse(0) && !host.Transfer(2),"no transfer during final seconds");
        }

        private static void CheckHubPurchases()
        {
            var a=new Wire{LocalPeerId=1};
            var b=new Wire{LocalPeerId=2,Other=a};
            a.Other=b;
            using var host=new ExpeditionLink(a,()=>1);
            using var guest=new ExpeditionLink(b,()=>1);
            host.Tick();
            int lance=host.Lab.Price(Research.Lance), cost=host.Lab.Price(Research.BurnerRadius);
            int budget=cost+lance+host.Lab.Price(Research.Water);
            Fund(host.Lab,budget);
            host.Arrive(); host.Tick(); guest.Arrive(); guest.Tick();
            var screen=StationView.Terminal+StationView.TerminalAngle*Vector3.back;
            Check(StationView.AtTerminal(screen) && !StationView.AtHatch(screen),"terminal priority");
            guest.Lab.RestoreVolume(CrewResearch.WaterThreshold);
            Check(guest.PurchaseAt(Research.Water,screen) && !host.Lab.HasWater && host.Lab.Science==budget,
                "host rejects a guest-only threshold");
            // Same level displayed on two terminals before either sees the updated balance.
            Check(host.PurchaseAt(Research.BurnerRadius,screen) &&
                  guest.PurchaseAt(Research.BurnerRadius,screen),"concurrent requests");
            host.Tick();
            Check(guest.Lab.Science==budget-cost && guest.Lab.Level(Research.BurnerRadius)==1 &&
                  guest.Purchases==HubPurchase.Upgrade,"one debit per level");
            Check(guest.PurchaseAt(Research.Lance,screen),"guest unlock");
            Check(host.SetAboard(true,StationView.Hatch),"host aboard");
            var c=new Wire{LocalPeerId=3,Other=a};
            a.Other=c;
            using var late=new ExpeditionLink(c,()=>1);
            host.Tick();
            Check(late.Purchases==(HubPurchase.Upgrade|HubPurchase.Lance) && late.Purchases==host.Purchases &&
                  late.Lab.HasLance && late.Lab.Science==budget-cost-lance && late.PassengerCount==1,
                  "same plan on late arrival");
            host.Go(Stage.Hub); host.Arrive(); host.Tick();
            Check(late.Purchases==HubPurchase.None && late.Lab.HasLance,"only advice resets on new visit");
        }

        private static void CheckDoors()
        {
            const int museum=StationClub.MuseumDoor, garden=StationClub.GardenDoor;
            Vector3 hall=new(-8.74f,1.53f,-3.75f), balcony=new(12.85f,2.61f,StationClub.GardenZ-1.22f);
            Check(StationClub.Near(hall)==museum && StationClub.Near(balcony)==garden,"approach panels");
            Check(StationClub.Near(hall+Vector3.back)!=museum && StationClub.Near(balcony+Vector3.back)!=garden &&
                StationClub.Near(hall+Vector3.forward*2)!=museum && StationClub.Near(balcony+Vector3.forward*2)!=garden,
                "no door hints beyond range or inside rooms");

            var a=new Wire{LocalPeerId=1};
            var b=new Wire{LocalPeerId=2,Other=a};
            a.Other=b;
            using var host=new ExpeditionLink(a,()=>1);
            using var guest=new ExpeditionLink(b,()=>1);
            host.Tick();
            void Visit(int shift,float melted)
            {
                host.Restore(new WorldSave{Shift=shift,Duration=30,Progress=new(melted,0,0)});
                host.Arrive(); host.Tick(); guest.Arrive(); guest.Tick();
            }
            Visit(0,IceOcean.UnlockFraction-.000001f);
            using var hc=new StationCrew(host,null);
            using var gc=new StationCrew(guest,null);
            gc.Visible(false);
            using (var h=new StationClub(host,hc))
            using (var g=new StationClub(guest,gc))
            {
                gc.Tick(hall,0,0,true); g.Request(museum,ClubAction.Door);
                gc.Tick(balcony,0,0,true); g.Request(garden,ClubAction.Door);
                h.Tick(.01f);
                Check(!h.MuseumOpen && !h.GardenOpen && !g.MuseumOpen && !g.GardenOpen,"locked doors");
                h.OpenForTest(true,true);
                Check(!h.MuseumOpen && !h.GardenOpen,"test mode required");
                var original=host.Progress;
                Check(host.Tune(new DeveloperBalance{Active=true},host.Duration,host.Lab.Science,0),"test mode");
                g.OpenForTest(true,true);
                Check(!g.MuseumOpen && !g.GardenOpen,"guest cannot bypass progress");
                h.OpenForTest(false,true); h.Tick(.01f);
                Check(g.GardenOpen && !g.MuseumOpen && !g.Open && a.LastReliable,"only garden in test mode");
                h.OpenForTest(true,false); h.Tick(.01f);
                Check(g.MuseumOpen && g.GardenOpen && !g.Open && a.LastReliable,"test doors replicated");
                Check(!h.GardenUnlocked && !h.MuseumUnlocked && host.Shift==0 &&
                    host.Progress.Melted==original.Melted,"test doors preserve progress");
            }
            host.Go(Stage.Hub);
            Visit(1,IceOcean.UnlockFraction);
            using (var h=new StationClub(host,hc))
            using (var g=new StationClub(guest,gc))
            {
                Check(g.MuseumUnlocked && g.GardenUnlocked,"saved milestones");
                Check(!h.GardenOpen && !h.MuseumOpen && !g.MuseumOpen && !g.GardenOpen,"test doors reset on arrival");
                gc.Tick(hall,0,0,true);
                g.Request(garden,ClubAction.Door); g.Request(museum,ClubAction.Join);
                Check(!h.GardenOpen && !h.MuseumOpen,"wrong position or action");
                Check(host.SetAboard(true,StationView.Hatch),"board for door test");
                h.Request(garden,ClubAction.Door);
                Check(!h.GardenOpen && host.SetAboard(false,StationView.Hatch),"passenger cannot open");
                g.Request(museum,ClubAction.Door); h.Tick(.01f);
                Check(g.MuseumOpen && !g.GardenOpen && !g.Open,"museum only");
                var stale=a.LastPacket;
                g.Request(museum,ClubAction.Door);
                gc.Tick(balcony,0,0,true); g.Request(garden,ClubAction.Door);
                h.Request(3,ClubAction.Door); h.Tick(.01f);
                a.Send(stale,false);
                Check(g.MuseumOpen && g.GardenOpen && g.Open,"door flags and stale snapshot");
            }
            host.Go(Stage.Hub);
            Visit(2,IceOcean.UnlockFraction);
            using var next=new StationClub(guest,gc);
            Check(next.MuseumUnlocked && next.GardenUnlocked && !next.MuseumOpen && !next.GardenOpen,
                "access persists but doors reset");
        }

        private static void CheckSeats()
        {
            var a=new Wire{LocalPeerId=1};
            var b=new Wire{LocalPeerId=2,Other=a};
            a.Other=b;
            using var host=new ExpeditionLink(a,()=>1);
            using var guest=new ExpeditionLink(b,()=>1);
            host.Tick();host.Arrive();host.Tick();guest.Arrive();guest.Tick();
            using var hc=new StationCrew(host,null);
            using var gc=new StationCrew(guest,null);
            using var h=new StationClub(host,hc);
            using var g=new StationClub(guest,gc);
            gc.Visible(false);
            h.Tick(.01f);
            void Sit(StationClub c,int i) => c.Request(1,ClubAction.Sit,new Vector2(i,0));
            gc.Tick(new Vector3(3.45f,2.61f,11.51f),0,0,true);
            Sit(g,5);
            Check(h.Free(5),"chair out of reach");
            Sit(g,3);h.Tick(.01f);
            Check(g.Resting(2)==3 && h.Resting(2)==3 && a.LastReliable,"guest seated");
            Sit(h,3);Sit(g,2);
            Check(h.Resting(1)<0 && h.Free(2),"single occupancy");
            Sit(h,2);h.Tick(.01f);
            Check(g.Resting(1)==2,"adjacent seats");
            g.Request(1,ClubAction.Stand);h.Request(1,ClubAction.Stand);h.Tick(.01f);
            Check(g.Free(2) && g.Free(3),"stand up");
            gc.Tick(new Vector3(3.85f,2.61f+StationSeats.Stool,7.9f),0,0,true);
            Sit(g,0);h.Tick(.01f);
            h.Request(1,ClubAction.Practice);
            Check(h.StoolsBusy && !h.Games[1].Playing,"stool reserved");
            a.Other=null;host.Tick();h.Tick(.01f);
            Check(!h.StoolsBusy,"seat released on disconnect");
            h.Request(1,ClubAction.Practice);
            Check(h.Games[1].Playing && !h.Free(0) && !h.Free(1),"players reserve stools");
        }

        private static void CheckPuckProjection()
        {
            var match=new ClubMatch(Table.Hockey);
            match.Seats[0]=1; match.Seats[1]=2; match.Delay=0;
            var ice=match.Ice;
            var preview=new HockeyMotion();
            ice.Puck=new(.82f,.24f);
            ice.Velocity=new(4,.3f);
            preview.Project(ice,.04f,false);
            Check(preview.Velocity.x<0 && preview.Puck.x<.88f && ice.Puck.x==.82f,"preview wall bounce");
            match.Tick(.04f);
            Check(preview.Puck==ice.Puck && preview.Velocity==ice.Velocity,"same wall physics");
            ice.Puck=new(0,-.98f); ice.Velocity=new(0,-3);
            ice.Targets[0]=new(0,-1.10f);
            preview.Project(ice,.03f,false);
            Check(preview.Velocity.y>0 && ice.Handles[0].y==-1.27f,"preview moving striker");
            match.Tick(.03f);
            Check(preview.Puck==ice.Puck && preview.Handles[0]==ice.Handles[0],"same striker physics");
            ice.Puck=Vector2.zero; ice.Velocity=Vector2.right;
            preview.Project(ice,2,false);
            Check(preview.Puck.x>.07f && preview.Puck.x<=.081f,"limited during packet loss");
            ice.Puck=new(0,1.60f); ice.Velocity=new(0,4);
            preview.Project(ice,.06f,false);
            Check(preview.Puck.y==1.62f && ice.Puck.y==1.60f && match.Points[0]==0,"host confirms goal");
        }

        private static void WatchTable(int index)
        {
            var a=new Wire{LocalPeerId=1};
            var b=new Wire{LocalPeerId=2,Other=a};
            var c=new Wire{LocalPeerId=3,Other=a};
            a.Guests.Add(2,b);
            a.Guests.Add(3,c);
            using var host=new ExpeditionLink(a,()=>1);
            using var guest=new ExpeditionLink(b,()=>1);
            using var observer=new ExpeditionLink(c,()=>1);
            host.Tick(); host.Arrive(); host.Tick();
            guest.Arrive(); guest.Tick(); observer.Arrive(); observer.Tick();
            using var hc=new StationCrew(host,null);
            using var gc=new StationCrew(guest,null);
            using var h=new StationClub(host,hc);
            using var g=new StationClub(guest,gc);
            using var watch=new StationClub(observer,null);
            Vector3 eye=index==0?new(0,2.61f,7):index==1?new(2.7f,2.61f,9):new(-3,2.61f,11);
            gc.Visible(false);
            gc.Tick(eye,0,0,true);
            var remote=g.Games[index];
            var table=h.Games[index];
            var mirror=watch.Games[index];
            h.Tick(.01f);
            g.Request(index,ClubAction.Practice); h.Tick(.01f);
            Check(remote.Seat(2)==0 && mirror.Seats[1]==ClubMatch.Bot && table.Playing,"direct practice "+index);
            h.Request(index,ClubAction.Join);
            Check(h.Active(1)==null,"occupied table");
            g.Request(index,ClubAction.Leave); h.Tick(.01f);
            h.Request(index,ClubAction.Join); h.Tick(.01f);
            Check(remote.Waiting && mirror.Waiting && !table.Playing,"waiting "+index);
            g.Request(index,ClubAction.Practice);
            Check(table.Waiting,"only the owner may switch to AI");
            g.Request(index,ClubAction.Join); h.Tick(.01f);
            Check(mirror.Playing && mirror.Seat(3)<0,"spectator "+index);
            if (index==0)
            {
                table.Delay=0; table.Points[1]=ClubMatch.Goals-1;
                CheckPuckProjection();
                table.Ice.Puck=new(0,-1.61f); table.Ice.Velocity=new(0,-2);
                h.Tick(.02f);
                Check(a.LastReliable && remote.Result==1 && mirror.Result==1 && mirror.Points[1]==ClubMatch.Goals,"guest wins");
            }
            else if (index==1)
            {
                h.Request(1,ClubAction.Move,new(16,25)); h.Tick(.01f);
                Check(mirror.Turn==1 && mirror.Board.Cells[25]==1 && remote.Board.Cells[25]==1,"visible board");
                Check(mirror.MoveFrom==16 && mirror.MoveTo==25,"visible move");
            }
            else
            {
                g.Request(2,ClubAction.TakeDart);
                h.Request(2,ClubAction.Throw,new(0,.28f),.58f); h.Tick(.01f);
                Check(!table.Drawing && table.Delay==0,"wrong player or missing pickup");
                h.Request(2,ClubAction.TakeDart); h.Tick(.01f);
                Check(a.LastReliable && remote.Drawing && mirror.Drawing,"visible pickup");
                h.Request(2,ClubAction.Aim,new(.15f,-.12f),.32f);
                h.Request(2,ClubAction.Throw,new(0,.28f),.58f); h.Tick(.01f);
                Check(mirror.DartAim==new Vector2(0,.28f) && mirror.DartPower==.58f &&
                    mirror.Delay>ClubMatch.Flight+ClubMatch.Recover && mirror.Throws==0,"visible windup");
                for (int frame=0;frame<13;frame++) h.Tick(.08f);
                Check(table.DrawTime==ClubMatch.Raise && table.Points[0]==0 && table.Delay>ClubMatch.Recover &&
                    table.Delay<ClubMatch.Flight+ClubMatch.Recover,"no points before impact");
                for (int frame=0;frame<14;frame++) h.Tick(.08f);
                using var late=new StationClub(observer,null);
                g.Request(2,ClubAction.TakeDart); h.Tick(.01f);
                g.Request(2,ClubAction.Throw,Vector2.zero,.58f); h.Tick(.01f);
                Check(mirror.Thrower==1 && mirror.Drawing && mirror.Throws==1,"guest throws");
                for (int frame=0;frame<27;frame++) h.Tick(.08f);
                var joined=late.Games[2];
                Check(joined.HitMask==3 && joined.Hits[0]==table.Hits[0] && joined.Hits[1]==table.Hits[1] &&
                    mirror.Points[1]==50 && remote.Points[0]==60,"late dart history");
                h.Request(2,ClubAction.TakeDart); h.Tick(.01f);
                h.Request(2,ClubAction.Throw,Vector2.zero,.58f); h.Tick(.01f);
                Check(mirror.Drawing && mirror.Delay>0 && watch.PlaceOf(1)==DartPose.FirstPlace &&
                    watch.PlaceOf(2)==DartPose.FirstPlace+1,"spectator stances");
            }
            g.Request(index,ClubAction.Leave); h.Tick(.01f);
            Check(!remote.Playing && !mirror.Playing && h.Active(1)==null,"release seats "+index);
            if (index==2)
                Check(!mirror.Drawing && mirror.Delay==0 && mirror.HitMask==0 &&
                    watch.PlaceOf(1)<0 && watch.PlaceOf(2)<0,"cancel pending throw on leave");
        }

        private static void Pair(int index)
        {
            var a=new Wire{LocalPeerId=1};
            var b=new Wire{LocalPeerId=2,Other=a};
            a.Other=b;
            using var host=new ExpeditionLink(a,()=>1);
            using var guest=new ExpeditionLink(b,()=>1);
            host.Tick(); host.Arrive(); host.Tick(); guest.Arrive(); guest.Tick();
            Check(host.ConnectedPeers.Count==1 && guest.ConnectedPeers.Count==1,"transport");
            using var hc=new StationCrew(host,null);
            using var gc=new StationCrew(guest,null);
            using var h=new StationClub(host,hc);
            using var g=new StationClub(guest,gc);
            gc.Visible(false);
            gc.Tick(index==0?new(0,2.61f,7):index==1?new(2.7f,2.61f,9):new(-3,2.61f,11),0,0);
            h.Request(index,ClubAction.Join); h.Tick(.01f);
            Check(g.Games[index].Seats[0]==1,"seat replication");
            g.Request(index,ClubAction.Join); h.Tick(.01f);
            var m=h.Games[index];
            var replica=g.Games[index];
            Check(m.Playing && replica.Playing && replica.Seat(2)==1,"second seat "+index);
            if (index==0)
            {
                g.Request(0,ClubAction.Aim,new(.54f,-4));
                m.Delay=0; h.Tick(.08f);
                Check(m.Ice.Handles[1].x>0 && m.Ice.Handles[1].y>0,"guest striker");
                for (int goal=1;goal<=10;goal++)
                {
                    m.Delay=0; m.Ice.Puck=new(0,1.61f); m.Ice.Velocity=new(0,2);
                    h.Tick(.02f);
                    Check(replica.Points[0]==goal && replica.Result==m.Result,"goal replication "+goal);
                    Check(m.Points[0]==goal && m.Result==(goal<10?-1:0),"goal "+goal);
                }
            }
            else if (index==1)
            {
                g.Request(1,ClubAction.Move,new(16,25));
                Check(m.Board.Cells[16]==1,"out of turn");
                h.Request(1,ClubAction.Move,new(16,25)); h.Tick(.01f);
                g.Request(1,ClubAction.Move,new(41,32)); h.Tick(.01f);
                Check(m.Turn==0 && replica.Board.Cells[32]==2 && replica.Board.Cells[25]==1,"alternating moves");
            }
            else
            {
                for (int i=0;i<20;i++)
                {
                    var actor=i%2==0?h:g;
                    actor.Request(2,ClubAction.TakeDart); h.Tick(.01f);
                    actor.Request(2,ClubAction.Throw,i%2==0?new(0,.28f):Vector2.zero,.58f);
                    for (int frame=0;frame<27;frame++) h.Tick(.08f);
                    Check(replica.Throws==i+1,"throw "+i);
                }
                Check(replica.Result==0 && replica.Points[0]==600 && replica.Points[1]==500,"darts result");
            }
            g.Request(index,ClubAction.Leave); h.Tick(.01f);
            Check(h.Active(1)==null && g.Active(2)==null,"leave");
            g.Request(index,ClubAction.Join); h.Tick(.01f);
            Check(h.Active(2)!=null,"rematch");
            a.Other=null;host.Tick();h.Tick(.01f);
            Check(h.Active(2)==null,"disconnect");
            h.Request(index,ClubAction.Join); h.Request(index,ClubAction.Practice);
            Check(m.Playing && m.Seats[1]==ClubMatch.Bot,"practice");
        }
    }
}
#endif
