#if UNITY_EDITOR
// Run together with OceanReview.cs and EndgameReview.cs, with the arguments
// -executeMethod OceanReview.Run -oceanRoute 0 -climate. No preview wallet.
using System;
using System.Collections.Generic;
using System.IO;
using LittlePlanet.PlanetSystem;
using UnityEngine;
using Stage=LittlePlanet.PlanetSystem.Stage;

public static partial class OceanReview
{
    static partial void ReviewClimate(Planet p,ExpeditionLink link,int count,int site,int day,ref bool done)
    {
        if(!Array.Exists(Environment.GetCommandLineArgs(),s=>s=="-climate")) return;
        done=true;
        p.ClearBiomes();
        var lab=link.Lab;
        var v=p.Ice.Volume;
        bool active=Array.Exists(Environment.GetCommandLineArgs(),s=>s=="-seekIce");
        string dir=active ? "ClimateActive" : "Climate";
        Directory.CreateDirectory(dir);
        using var csv=new StreamWriter($"{dir}/climate-{count}.csv");
        csv.WriteLine("crew,day,site,seconds,heat_s,water_s,manual_m3,manual_kg,auto_m3,auto_kg,total_m3,dry_kg,melt,green,temp,work_science,auto_science,balance,orders,clear,planted");
        var terminal=StationView.Terminal+StationView.TerminalAngle*Vector3.back;
        var orders=new List<string>();
        void Buy()
        {
            orders.Clear();
            while(StationScene.SuggestedUpgrade(link)?.item is Research item)
            {
                Check(orders.Count<125 && link.PurchaseAt(item,terminal),"purchase "+item);
                orders.Add(item.ToString());
            }
        }
        link.Progress=new PlanetProgress(v.GlobalMeltFraction,0,p.BiomassKg,(float)(v.DryMass()/v.Capacity));
        int sea=day,poles=0,ice=0;
        for(int visit=0;visit<=400;visit++)
        {
            float heat=0,water=0;
            int duration=0;
            if(visit>0)
            {
                day++;
                link.Go(Stage.Hub);
                link.Arrive();
                site=day==poles+1 ? 4 : (site+1)%link.OpenSites;
                lab.Destination=(byte)site;
                p.LandingIndex=site;
                duration=link.Duration;
                lab.Begin(p);
                var old=link.Progress;
                // Continue the actual mixed-tool route through the upgrade
                // phase. Once the landing zone is restored, monitor the fleet
                // on rotating sites. Never invent a manual yield on bare soil.
                if(visit<=12 || day==poles+1 || day==poles+2)
                    Work(p,lab,visit,count,duration,4+4*((visit-1)%4),out heat,out water);
                else if(active)
                {
                    // Crews fan out toward the closest visible ice rim. No
                    // teleport, extra movement speed or assumed harvest.
                    var goals=new Vector3[count];
                    var field=(byte[])typeof(IceVolume).GetField("biomes",Private).GetValue(v);
                    float near=float.MaxValue;
                    for(int k=0;k<count;k++)
                    {
                        float best=float.MaxValue;
                        var lane=Quaternion.AngleAxis(360f*k/count+visit*37,p.Landing)*p.Sites.Look(site);
                        foreach(var tile in p.Tiles)
                        {
                            if(field[tile.Index]!=0 || !p.Ice.InBelt(tile.Center)) continue;
                            var axis=tile.Center.normalized;
                            float distance=Vector3.Angle(p.Landing,axis)*Mathf.Deg2Rad*p.Radius;
                            float score=distance-10*Vector3.Dot(lane,Vector3.ProjectOnPlane(axis,p.Landing).normalized);
                            if(score>=best) continue;
                            goals[k]=axis;
                            best=score;
                            near=Mathf.Min(near,distance);
                        }
                    }
                    float speed=SurfaceSession.WalkSpeed*FpsInput.Speed(true,0,lab.SprintFactor);
                    if(near<float.MaxValue)
                        Work(p,lab,visit,count,duration,Mathf.Clamp(1.7f+(near-4)/speed,3,duration-3),out heat,out water,0,goals);
                }
                link.ResolveShift(p,count);
                Check(link.Progress.Melted>=old.Melted && link.Progress.Green>=old.Green &&
                    lab.TotalMelted==(float)v.Removed && lab.Science>=0,"progress or budget regressed");
            }
            Buy();
            var g=link.Progress;
            if(poles==0 && lab.Level(Research.Poles)>0) poles=day;
            if(ice==0 && g.Melted>=1) ice=day;
            csv.WriteLine($"{count},{day},{site},{duration},{heat:F3},{water:F3},{(visit==0 ? 0 : lab.Melted):F4},{(visit==0 ? 0 : lab.Grown):F4},{g.AutoIce:F4},{g.AutoGrowth:F4},{v.Removed:F5},{v.DryMass():F5},{g.Melted:F9},{g.Green:F9},{g.TemperatureC:F3},{(visit==0 ? 0 : lab.BaseReward+lab.BonusReward)},{g.AutoScience},{lab.Science},{string.Join("+",orders)},{v.ClearedTiles},{v.PlantedTiles}");
            csv.Flush();
            if(visit%20==0 || day==poles || day==ice)
                Debug.Log($"QA climate n={count} day={day} ice={g.Melted:F4} plants={g.Green:F4} science={lab.Science} buy={string.Join("+",orders)}");
            if(day==poles || g.Complete) CheckClimateSnapshot(p,link,count,day);
            if(!g.Complete) continue;
            Check(poles>0 && v.ClearedTiles==p.Tiles.Count && v.PlantedTiles==p.Tiles.Count &&
                Math.Abs(v.DryMass()-v.Capacity)<.001 && g.Atmosphere==100,"early completion");
            var map=v.CaptureGlobe();
            Check(OrbitalMelt.Valid(map,0),"orbital map");
            foreach(var tile in p.Tiles)
                Check(p.Ice.InBelt(tile.Center) && !Physics.Raycast(p.transform.TransformPoint(tile.Center.normalized*155),
                    -p.transform.TransformDirection(tile.Center.normalized),65,IceVolume.Mask),"ice at finish");
            int budget=lab.Science;
            lab.Begin(p);
            link.ResolveShift(p,count);
            Check(link.Progress.Complete && lab.Science==budget && link.Progress.AutoScience==0 &&
                lab.Grown==0 && lab.Melted==0,"repeat payment");
            Debug.Log($"QA PASS climate n={count} sea={sea} poles={poles} ice={ice} complete={day} dry={v.DryMass():F2} globe={map.Length}");
            p.ClearBiomes();
            return;
        }
        throw new Exception("campaign timeout");
    }

    static void CheckClimateSnapshot(Planet p,ExpeditionLink link,int count,int day)
    {
        var v=p.Ice.Volume;
        float mass=p.BiomassKg;
        double dry=v.DryMass();
        int science=link.Lab.Science;
        // Match Expedition.SaveIce, including the real seeds and sparse records.
        using var data=new MemoryStream();
        using(var w=new BinaryWriter(data,System.Text.Encoding.UTF8,true))
        {
            w.Write(p.WorldSeed);
            w.Write(p.MountainSeed);
            w.Write(v.Removed);
            foreach(int id in v.Modified) v.WriteBlock(w,id);
        }
        var bytes=data.ToArray();
        // The route advances days without a launch. Give the isolated checkpoint
        // its real shift number without changing the running expedition.
        using var host=new ExpeditionLink(new ClubTests.Wire{LocalPeerId=1},()=>1);
        host.Go(Stage.Hub);
        host.Restore(new WorldSave(link.Lab){Shift=day,Duration=link.Duration,
            Progress=link.Progress,Globe=v.CaptureGlobe()});
        WorldSave.Store(host,bytes);
        var save=WorldSave.Load(out bool recovered);
        Check(save!=null && !recovered && save.Shift==day && save.Duration==link.Duration &&
            save.Progress.Equals(link.Progress) && save.Lab.Science==science &&
            save.Lab.Destination==link.Lab.Destination && bytes.AsSpan().SequenceEqual(save.Ice) &&
            host.GlobeMap.AsSpan().SequenceEqual(save.Globe),"climate save round trip");
        foreach(Research item in Enum.GetValues(typeof(Research)))
            Check(save.Lab.Level(item)==link.Lab.Level(item),"saved research "+item);

        T Read<T>(string key)=>(T)typeof(PlanetIce).GetField(key,Private).GetValue(p.Ice);
        try
        {
            using var copy=new IceVolume(p,Read<List<Vector3>>("surface"),Read<float>("thickness"),
                Read<float>("latitudeLimit"));
            ((GameObject)typeof(IceVolume).GetField("root",Private).GetValue(copy)).SetActive(false);
            copy.OpenLatitudes(save.Lab.Level(Research.Poles)>0);
            for(int pass=0;pass<3;pass++)
            {
                // A save supplies the total. A guest derives it from scratch on
                // every full baseline, even if its planet instance was reused.
                bool restoring=pass==0;
                if(restoring) p.BiomassKg=save.Progress.BiomassKg;
                else copy.ResetIrrigation();
                using var r=new BinaryReader(new MemoryStream(save.Ice,false));
                Check(r.ReadInt32()==p.WorldSeed && r.ReadInt32()==p.MountainSeed,"climate seeds");
                copy.Removed=r.ReadDouble();
                while(r.BaseStream.Position<r.BaseStream.Length) copy.ReadBlock(r,restoring);
                Check(copy.Removed==v.Removed && copy.OpenWorld && copy.ClearedTiles==v.ClearedTiles &&
                    copy.PlantedTiles==v.PlantedTiles && Math.Abs(copy.DryMass()-dry)<.001 &&
                    Mathf.Approximately(p.BiomassKg,mass),$"climate pass {pass} mass {p.BiomassKg} expected {mass}");
                // The first record includes both unused drone budgets, automatic
                // biomass and the state of each tile, not just their totals.
                using var climate=new MemoryStream();
                using(var w=new BinaryWriter(climate,System.Text.Encoding.UTF8,true))
                    copy.WriteBlock(w,IceVolume.ClimateRecord);
                Check(climate.ToArray().AsSpan().SequenceEqual(bytes.AsSpan(16,(int)climate.Length)),
                    "climate state pass "+pass);
            }
        }
        finally { p.BiomassKg=mass; }
        Check(p.Ice.Volume==v && link.Lab.Science==science && v.DryMass()==dry &&
            v.Removed==BitConverter.ToDouble(bytes,8),"climate snapshot changed campaign");
        Debug.Log($"QA PASS climate snapshot n={count} day={day} guest=2 mass={mass:F2} dry={dry:F2}");
    }
}
#endif
