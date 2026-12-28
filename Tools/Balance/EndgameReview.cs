#if UNITY_EDITOR
// Copy together with OceanReview.cs into Assets in a disposable Unity project.
// -batchmode -force-d3d11 -executeMethod OceanReview.Run -oceanRoute 0 -endgame
// Second run: replace -endgame with -endgameStrips to compare separate passes.
using System;
using System.Collections.Generic;
using System.IO;
using LittlePlanet.PlanetSystem;
using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    internal sealed partial class IceVolume
    {
        // Count the same density samples and trapezoid weights as CarveBlock.
        // accessible uses block centres instead. It controls sea level, not
        // whether the beam can remove each individual sample.
        internal void Census()
        {
            if (planet.Sites.BaseCount!=4 || planet.CurrentWaterRadius<=0 || highWater<=0)
                throw new InvalidOperationException("expected the standard wet world");
            var outside=Vector3.up*planet.Radius;
            var touched=new HashSet<int>();
            if (Carve(outside,1,touched,out _,1.71f) ||
                Irrigate(outside,1,touched,new HeatTool(1.6f,9.2f,2.75f))!=0 || touched.Count>0)
                throw new InvalidOperationException("polar restriction changed");
            double full=0, belt=0, dry=0, land=0, early=0, rim=0, area=0;
            long soil=0,border=0;
            double low=PlanetLayout.Active.WaterRadius;
            using var w=new StreamWriter("Endgame/terrain.csv");
            w.WriteLine("quad,nearest_m,ice_m3,soil_m2,dry_m2,cells,edge_cells");
            var free=new bool[Slab];
            for(int id=0;id<blocks.Length;id++)
            {
                ref var q=ref blocks[id];
                int weight=0;
                var pts=Grid(id).points;
                for(int z=1;z<=Cells;z++)
                for(int n=0;n<Slab;n++)
                {
                    bool ok=Mathf.Abs(pts[z*Slab+n].normalized.y)<=latitude;
                    if (z==1) free[n]=ok;
                    if (!ok) continue;
                    int x=n%Width,y=n/Width;
                    weight+=(x==0 || x==Cells ? 1 : 2)*(y==0 || y==Cells ? 1 : 2);
                }
                double ice=weight*(double)q.area*thickness/(4*Cells*Cells*Cells);
                full+=(double)q.area*thickness;
                belt+=ice;
                var normal=SeaNormal(q);
                int arid=0,wettable=0,edge=0;
                double size=(double)q.area/SoilCount;
                for(int y=0;y<Cells;y++)
                for(int x=0;x<Cells;x++)
                {
                    var point=Centre(q,x,y);
                    float level=Vector3.Dot(point,normal);
                    if (level>highWater) land+=size;
                    if (Mathf.Abs(point.normalized.y)>latitude) continue;
                    wettable++;
                    if (level>low) early+=size;
                    if (level<=highWater) continue;
                    arid++;
                    int j=x+y*Width;
                    if (!free[j] || !free[j+1] || !free[j+Width] || !free[j+Width+1]) edge++;
                }
                if (weight==0 && wettable==0) continue;
                soil+=arid;
                border+=edge;
                dry+=size*arid;
                area+=size*wettable;
                rim+=size*edge;
                float nearest=180;
                for(int k=0;k<planet.Sites.BaseCount;k++)
                    nearest=Mathf.Min(nearest,Vector3.Angle(q.bounds.center,planet.Sites.Normal(k)));
                nearest*=Mathf.Deg2Rad*planet.Radius;
                w.WriteLine($"{id},{nearest:F5},{ice:F8},{size*wettable:F8},{size*arid:F8},{arid},{edge}");
            }
            if(Math.Abs(totalVolume-full)>.01 || belt>=totalVolume || land<=dry || dry<=0 || rim>=dry)
                throw new InvalidOperationException("invalid census");
            File.WriteAllText("Endgame/census.csv",
                "total_m3,datum_m3,belt_m3,land_m2,belt_m2,low_dry_m2,high_dry_m2,high_dry_cells,border_cells,border_m2,high_dry_kg,low_m,high_m\n"+
                $"{full:F6},{accessible:F6},{belt:F6},{land:F6},{area:F6},{early:F6},{dry:F6},{soil},{border},{rim:F6},{dry*KilogramsPerSquareMetre:F6},{low:F4},{highWater:F4}\n");
            Debug.Log($"QA census volume={full:F3} belt={belt:F3} datum={accessible:F3} dry={dry:F3} finalKg={dry*KilogramsPerSquareMetre:F3} edge={rim:F2}");
        }

        // BiomassKg includes former lowlands. Count only growth that is still
        // on dry land after the sea reaches its maximum height.
        internal double PersistentKg()
        {
            double total=0;
            foreach(var pair in gardens)
            {
                int id=pair.Key,units=0;
                ref var q=ref blocks[id];
                var normal=SeaNormal(q);
                for(int j=0;j<SoilCount;j++)
                    if(pair.Value.cover[j]!=0 && Vector3.Dot(Centre(q,j%Cells,j/Cells),normal)>highWater)
                        units+=pair.Value.cover[j];
                total+=Yield(id,units);
            }
            return total;
        }
    }
}

// Same mutable ice, soil and wallet as at the end of the scanner shift.
// Each player cuts a direction across the belt, waters the exposed strip,
// and then continues. No implicit area credit for holding either button.
public static partial class OceanReview
{
    static partial void ReviewLateGame(Planet p,ExpeditionLink link,int count,int site,int day,ref bool done)
    {
        if (Array.Exists(Environment.GetCommandLineArgs(),s=>s=="-endgameStrips"))
        {
            ComparePasses(p,link,count);
            done=true;
            return;
        }
        if (!Array.Exists(Environment.GetCommandLineArgs(),s=>s=="-endgame")) return;
        done=true;
        Directory.CreateDirectory("Endgame");
        var ice=p.Ice;
        var v=ice.Volume;
        if (count==1) v.Census();
        var lab=link.Lab;
        Check(lab.HasDuo && lab.HasScanner && link.Progress.HasWater,"expected scanner after Duo");
        var pos=StationView.Terminal+StationView.TerminalAngle*Vector3.back;
        using var csv=new StreamWriter($"Endgame/after-{count}.csv");
        csv.WriteLine("crew,shift,site,seconds,start_s,heat_s,water_s,heat_r,water_r,ice_m3,growth_kg,dry_gain_kg,total_m3,total_kg,dry_kg,science,balance,orders,finished");
        var orders=new List<string>();
        bool Shop()
        {
            orders.Clear();
            while(StationScene.SuggestedUpgrade(link,includeClimate:false)?.item is Research item)
            {
                Check(orders.Count<100 && link.PurchaseAt(item,pos),"late purchase "+item);
                orders.Add(item.ToString());
            }
            return lab.Level(Research.DuoPower)==5 && lab.Level(Research.Duration)==5 &&
                lab.Level(Research.Sprint)==5 && lab.Level(Research.LancePower)==5 &&
                lab.Level(Research.DuoRadius)==5 && lab.Level(Research.WaterRadius)==5 &&
                lab.Level(Research.WaterPower)==5 && lab.Level(Research.LanceRadius)==5 &&
                lab.Level(Research.WaterReach)==5 && lab.Level(Research.LanceReach)==5 &&
                lab.Level(Research.DuoReach)==5;
        }
        double dry=v.PersistentKg();
        bool max=Shop();
        csv.WriteLine($"{count},{day},{site},0,0,0,0,0,0,0,0,0,{v.Removed:F5},{p.BiomassKg:F5},{dry:F5},0,{lab.Science},{string.Join("+",orders)},{(max?1:0)}");
        csv.Flush();
        int completed=0;
        for(int visit=1;visit<=45;visit++)
        {
            site=(site+1)%link.OpenSites;
            p.LandingIndex=site;
            int duration=link.Duration;
            float beforeHeat=lab.Tool(FieldTool.Duo).Radius,beforeWater=lab.Tool(FieldTool.Duo,true).Radius;
            lab.Begin(p);
            bool capped=max;
            float delay=(visit%4) switch { 1=>4, 2=>8, 3=>12, _=>16 };
            Work(p,lab,visit,count,duration,delay,out float heat,out float water);
            double updated=v.PersistentKg();
            p.SetEquatorMelt(v.MeltFraction);
            link.Progress=new PlanetProgress(v.GlobalMeltFraction,0,p.BiomassKg);
            int balance=lab.Science;
            lab.Settle(p);
            int science=lab.Science-balance;
            Check(Math.Abs(science-lab.ExpectedScience(lab.Melted,lab.Grown))<=1,"income");
            Check(updated+.01>=dry && updated<=p.BiomassKg+.1 && v.Removed<=114026,"persistent progress");
            max=Shop();
            if(capped) completed++;
            csv.WriteLine($"{count},{day+visit},{site},{duration},{delay},{heat:F3},{water:F3},{beforeHeat:F2},{beforeWater:F2},{lab.Melted:F5},{lab.Grown:F5},{updated-dry:F5},{v.Removed:F5},{p.BiomassKg:F5},{updated:F5},{science},{lab.Science},{string.Join("+",orders)},{(max?1:0)}");
            csv.Flush();
            Debug.Log($"QA after crew={count} visit={visit} ice={lab.Melted:F1} dry={updated-dry:F1} balance={lab.Science} shop={orders.Count} capped={completed}");
            dry=updated;
            if (completed==4) break;
        }
        Check(completed==4,"did not reach full kit");
        Debug.Log($"QA PASS post-sea crew={count}");
    }

    // Independent late-tool test on the actual scanner-shift landscape.
    // Only the equipment is staged. No marks on the ice, wet cells or kg
    // are injected. Each irrigation pass follows the previous cut.
    static void ComparePasses(Planet p,ExpeditionLink link,int count)
    {
        var full=CrewResearch.ForPreview(30000);
        full.Settle(0,0,link.Lab.TotalMelted);
        foreach(var item in new[]{Research.Lance,Research.Water,Research.Duo,Research.Navigation,
            Research.Duration,Research.Sprint,Research.LanceRadius,Research.LanceReach,Research.LancePower,
            Research.WaterRadius,Research.WaterReach,Research.WaterPower,Research.DuoRadius,
            Research.DuoReach,Research.DuoPower})
            for(int r=0;r<CrewResearch.Limit(item);r++) Check(full.Buy(item,r,p.BiomassKg),"probe upgrade "+item);
        int duration=30+full.Level(Research.Duration)*CrewResearch.ExtraSeconds;
        Check(duration==80 && full.HasDuo && p.Sites.BaseCount==4,"late kit");
        var v=p.Ice.Volume;
        Directory.CreateDirectory("Passes");
        using var csv=new StreamWriter($"Passes/strip-{count}.csv");
        csv.WriteLine("crew,site,visit,pass,seconds,start_s,heat_s,water_s,ice_m3,growth_kg,dry_gain_kg");
        for(int route=0;route<8;route++)
        {
            int visit=route+1;
            p.LandingIndex=route%4;
            float delay=4+4*((route+2)%4);
            foreach(int mode in (route<4 ? new[]{1,2} : new[]{0}))
            {
                double start=v.Removed, green=v.PersistentKg();
                float biomass=p.BiomassKg;
                Work(p,full,visit,count,duration,delay,out float heat,out float water,mode);
                double thaw=v.Removed-start, dry=v.PersistentKg()-green;
                Check(thaw>=0 && dry>=0 && (mode!=1 || dry==0 && water==0) &&
                    (mode!=2 || thaw==0 && heat==0) && p.CurrentWaterRadius>0,"mode leak");
                csv.WriteLine($"{count},{p.LandingIndex},{visit},{mode},{duration},{delay},{heat:F3},{water:F3},{thaw:F5},{p.BiomassKg-biomass:F5},{dry:F5}");
                csv.Flush();
                Debug.Log($"QA strip crew={count} visit={visit} mode={mode} ice={thaw:F2} dry={dry:F2}");
            }
        }
        Debug.Log($"QA PASS strip crew={count}");
    }

    static void Work(Planet p,CrewResearch lab,int visit,int count,int duration,float delay,out float heat,out float water,int mode=0,Vector3[] goals=null)
    {
        const float dt=1f/Hz;
        var ice=p.Ice;
        var agents=new SurfacePose[count];
        var falling=new float[count];
        var others=new Dictionary<ulong,SurfacePose>();
        var dirty=new HashSet<int>();
        var burner=lab.Tool(FieldTool.Duo);
        var spray=lab.Tool(FieldTool.Duo,true);
        float reach=burner.Reach;
        int heatTicks=0,waterTicks=0;
        for(int k=0;k<count;k++)
        {
            var spawn=LandingSites.Slot(p.Landing,p.Sites.Look(p.LandingIndex),k,p.Radius);
            agents[k]=new SurfacePose{up=spawn,height=ice.Ground(spawn),tool=FieldTool.Duo};
        }
        for(int frame=0;frame<duration*Hz;frame++)
        {
            for(int k=0;k<count;k++)
            {
                ref var a=ref agents[k];
                float t=frame*dt;
                float work=t-delay-.15f*k;
                bool sprint=work<0;
                // Opposite headings, staggered latitude lanes. Steer back
                // toward the equator at the border instead of aiming at a pole.
                var east=Vector3.Cross(Vector3.up,a.up).normalized;
                int sign=((visit/4+k)%2==0 ? 1 : -1);
                float lat=(float)Math.Asin(a.up.y)*Mathf.Rad2Deg;
                float target=((visit*7+11*k)%25)-12;
                var heading=Quaternion.AngleAxis(Mathf.Clamp(target-lat,-8,8)*7*sign,a.up)*(east*sign);
                if(goals!=null)
                {
                    var course=Vector3.ProjectOnPlane(goals[k],p.Landing).normalized;
                    if(course.sqrMagnitude>.1f)
                    {
                        heading=Vector3.ProjectOnPlane(course,a.up).normalized;
                        // A sprint covering a quarter circumference can put the
                        // original tangent exactly along the radial direction.
                        if(heading.sqrMagnitude<.5f)
                            heading=Vector3.Cross(Vector3.Cross(p.Landing,course),a.up).normalized;
                    }
                    if(heading.sqrMagnitude<.5f) heading=Vector3.Cross(a.up,Vector3.forward).normalized;
                }
                float phase=work%5.4f;
                bool melt=!sprint && phase<2.65f;
                bool plant=!sprint && phase>=2.85f && phase<5.15f;
                bool walking=sprint || melt && phase<1.95f || plant && phase<3.8f;
                if(mode!=0)
                {
                    // Both passes use the same route, pauses and start slots.
                    // Changed ground and collisions can still alter the path.
                    melt=mode==1 && !sprint && phase<4.85f;
                    plant=mode==2 && !sprint && phase<4.85f;
                    walking=sprint || phase<4.1f;
                }
                float move=walking && t>=1.7f ? SurfaceSession.WalkSpeed*FpsInput.Speed(sprint,0,lab.SprintFactor) : 0;
                bool jump=(sprint && frame%29==0 || melt && phase<.14f) && move>0;
                a.height=ice.Move(ref a.up,a.height,heading*(move*dt),dt,ref falling[k],jump);
                heading=Vector3.ProjectOnPlane(heading,a.up).normalized;
                float pan=melt ? 36*Mathf.Sin(phase*4) : 59*Mathf.Sin((phase-2.85f)*4);
                float pitch=melt ? 32+18*Mathf.Sin(phase*3) : 57+20*Mathf.Cos(phase*3);
                if(mode!=0)
                {
                    pan=(melt ? 22 : 28)*Mathf.Sin(phase*4);
                    pitch=melt ? 27+19*Mathf.Sin(phase*3) : 66+11*Mathf.Cos(phase*3);
                }
                var aim=Quaternion.AngleAxis(pan,a.up)*heading;
                a.look=Quaternion.AngleAxis(pitch,Vector3.Cross(a.up,aim))*aim;
                Check(a.look.sqrMagnitude>.99f && a.look.sqrMagnitude<1.01f,"non-unit survey direction");
                if (k>0) others[(ulong)k]=a;
                if (melt)
                {
                    heatTicks++;
                    if (ice.Aim(a.Eye,a.look,out var hit,out bool allowed,reach) && allowed)
                        ice.Thaw(hit,a.look,dt,dirty,burner);
                }
                if (plant)
                {
                    waterTicks++;
                    if (ice.AimWater(a.Eye,a.look,out var wet,out bool fertile,spray) && fertile)
                        ice.Irrigate(wet,dt,dirty,spray);
                }
            }
            if(frame%3==0) ice.Volume.Settle(agents[0],others,dirty);
            dirty.Clear();
            ice.Volume.Flush();
            Physics.SyncTransforms();
        }
        heat=heatTicks*dt;
        water=waterTicks*dt;
    }
}
#endif
