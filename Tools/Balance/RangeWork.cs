#if UNITY_EDITOR
// Run inside the disposable Play Mode measurement project, outside Editor folders.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using LittlePlanet.PlanetSystem;
using UnityEngine;

public static class RangeWork
{
    const int Hz=30, End=30*Hz, Orient=2*Hz, Sprint=75, Work=135, Agree=Hz;
    static readonly int Flight=Mathf.RoundToInt(ExpeditionLink.TransferSeconds*Hz);
    const float Dt=1f/Hz;
    const BindingFlags Private=BindingFlags.NonPublic|BindingFlags.Instance;

    public static void Measure(Planet p)
    {
        var original=p.Ice;
        int previous=p.LandingIndex;
        var root=(GameObject)typeof(IceVolume).GetField("root",Private).GetValue(original.Volume);
        bool active=root.activeSelf;
        T Read<T>(string key)=>(T)typeof(PlanetIce).GetField(key,Private).GetValue(original);
        using var csv=new StreamWriter($"Range/work{Mathf.RoundToInt(p.Radius)}.csv");
        csv.WriteLine("radius,crew,route,startTile,plateauTile,startSpawnOK,firstIceM3,firstOutM,firstMaxPadM,gatherSeconds,gathered,maxPadAtGatherM,jumps,stalledPlayerSeconds,transferred,plateauSpawnOK,secondWorkSeconds,secondIceM3,totalIceM3,remainingSeconds,outsidePlayerSeconds,productivePlayers");
        root.SetActive(false);
        try
        {
            foreach(int count in new[]{1,2,4})
            foreach(string route in new[]{"near","deep","pit","stay","base"})
            {
                using var ice=new PlanetIce(p,Read<List<Vector3>>("surface"),Read<List<int>>("triangles"),
                    Mathf.Asin(Read<float>("latitudeLimit"))*Mathf.Rad2Deg,Read<float>("thickness"),
                    Read<float>("seconds"),0,null);
                Physics.SyncTransforms();
                Run(p,ice,count,route,csv);
                csv.Flush();
            }
        }
        finally
        {
            p.LandingIndex=previous;
            p.SetEquatorMelt(original.Volume.MeltFraction);
            root.SetActive(active);
            Physics.SyncTransforms();
        }
    }

    // Same support plane as SurfaceLandmarks.PlaceShuttle, on the isolated mantle.
    static Vector3 Pad(Planet p,PlanetIce ice)
    {
        var up=SurfaceLandmarks.PadNormal(p);
        var rotation=LandingSites.PadRotation(p.Landing,p.Sites.Forward(p.LandingIndex),up);
        float ground=0;
        for(int side=-1;side<=1;side+=2)
        for(int end=-1;end<=1;end+=2)
        {
            var normal=(up*p.Radius+LandingSites.Leg(rotation,side,end)).normalized;
            ground=Mathf.Max(ground,ice.Ground(normal)*Vector3.Dot(normal,up));
        }
        return up*ground;
    }

    static void Run(Planet p,PlanetIce ice,int count,string route,StreamWriter csv)
    {
        bool starter=route=="base";
        var tool=starter ? new HeatTool(.28f,2.15f,.65f) : new HeatTool(.81f,3.8f,1);
        var poses=new SurfacePose[count];
        var heading=new Vector3[count];
        var falling=new float[count];
        var stuck=new int[count];
        var earned=new double[count];
        var others=new Dictionary<ulong,SurfacePose>();
        var dirty=new HashSet<int>();
        int frame=0,jumps=0,stalls=0,outside=0;
        float outMetres=0;
        Vector3 pad=default;
        float Distance(int k)=>Vector3.Distance(poses[k].up*poses[k].height,pad);
        float Farthest()
        {
            float far=0;
            for(int k=0;k<count;k++) far=Mathf.Max(far,Distance(k));
            return far;
        }
        int Land(int site)
        {
            p.LandingIndex=site;
            var up=p.Landing;
            var look=Vector3.ProjectOnPlane(p.Sites.Look(site),up).normalized;
            var east=Vector3.Cross(Vector3.up,up).normalized;
            var inward=Vector3.ProjectOnPlane(up.y<0?Vector3.up:Vector3.down,up).normalized;
            pad=Pad(p,ice);
            int valid=0;
            for(int k=0;k<count;k++)
            {
                var u=LandingSites.Slot(up,look,k,p.Radius);
                poses[k]=new SurfacePose{up=u,height=ice.Ground(u),look=look,tool=starter ? FieldTool.Burner : FieldTool.Lance};
                if(ice.CanStand(u,poses[k].height) && Distance(k)<=9 && ice.InBelt(u)) valid++;
                // East, west, then diagonals towards the equator. Same lanes for all radii.
                heading[k]=(east*(k%2==0?1:-1)+inward*(k<2?0:.8f)).normalized;
                falling[k]=0;
                stuck[k]=0;
            }
            return valid;
        }

        void Tick(bool run=false,bool back=false,int work=-1)
        {
            for(int k=0;k<count;k++)
            {
                ref var a=ref poses[k];
                var from=a.up;
                bool moving=run || (back && Distance(k)>8.8f);
                var direction=Vector3.ProjectOnPlane(back?pad:heading[k],a.up).normalized;
                bool jump=moving && stuck[k]>=6 && falling[k]==0;
                if(jump){jumps++;stuck[k]=0;}
                var delta=moving ? direction*(2.45f*FpsInput.Speed(true,0,1)*Dt) : Vector3.zero;
                a.height=ice.Move(ref a.up,a.height,delta,Dt,ref falling[k],jump);
                float travel=Vector3.Distance(from,a.up)*a.height;
                if(run && frame<Orient+3*Sprint) outMetres+=travel;
                if(moving && travel<.015f){stuck[k]++;stalls++;}
                else stuck[k]=0;
                if(!ice.InBelt(a.up)) outside++;
                if(work>=0)
                {
                    float t=work*Dt;
                    var forward=Vector3.ProjectOnPlane(heading[k],a.up).normalized;
                    var ray=Quaternion.AngleAxis(79*Mathf.Sin(1.6f*t),a.up)*forward;
                    a.look=Quaternion.AngleAxis(42+12*Mathf.Sin(2.5f*t),Vector3.Cross(a.up,ray))*ray;
                    if(ice.Aim(a.Eye,a.look,out var hit,out var allowed,tool.Reach) && allowed)
                        earned[k]+=ice.Thaw(hit,a.look,Dt,dirty,tool);
                }
                if(k>0) others[(ulong)k]=a;
            }
            if(frame%3==0) ice.Volume.Settle(poses[0],others,dirty);
            dirty.Clear();
            ice.Volume.Flush();
            Physics.SyncTransforms();
            frame++;
        }

        int Visit(int sprintFrames)
        {
            for(int i=0;i<Orient && frame<End;i++) Tick();
            for(int i=0;i<sprintFrames && frame<End;i++) Tick(run:true);
            int fired=0;
            while(fired<Work && frame<End) Tick(work:fired++);
            return fired;
        }
        int startSite=starter?0:1;
        int spawnOK=Land(startSite);
        Visit(route=="deep" ? 3*Sprint : Sprint);
        double shore=ice.Volume.Removed;
        pad=Pad(p,ice);
        float far=Farthest();
        int start=frame;
        int gather=0,gathered=0,plateauOK=0,fired=0;
        float atGather=0;
        bool transfer=false;
        if(starter || route=="stay")
        {
            // Turn to fresh ice on the other side without crossing the thawed pit.
            for(int k=0;k<count;k++) heading[k]=-heading[k];
            fired=Visit(0);
        }
        else if(route=="pit")
        {
            // Intentionally keep running straight into the first cut.
            fired=Visit(Sprint);
        }
        else
        {
            while(Farthest()>9 && frame<End-Flight-Hz-Agree) Tick(back:true);
            gather=frame-start;
            if(Farthest()<=9)
                for(int i=0;i<Agree;i++) Tick(back:true);
            pad=Pad(p,ice);
            for(int k=0;k<count;k++) if(Distance(k)<=9) gathered++;
            atGather=Farthest();
            transfer=gathered==count && frame-start-gather>=Agree && End-frame>Flight+Hz;
            if(transfer)
            {
                frame+=Flight;
                plateauOK=Land(2);
                fired=Visit(Sprint);
            }
        }
        int productive=Array.FindAll(earned,n=>n>0).Length;
        double total=ice.Volume.Removed;
        csv.WriteLine(FormattableString.Invariant($"{p.Radius:F0},{count},{route},{p.Sites.Tile(startSite)},{p.Sites.Tile(2)},{spawnOK},{shore:F3},{outMetres/count:F3},{far:F3},{gather*Dt:F3},{gathered},{atGather:F3},{jumps},{stalls*Dt:F3},{(transfer?1:0)},{plateauOK},{fired*Dt:F3},{total-shore:F3},{total:F3},{(End-frame)*Dt:F3},{outside*Dt:F3},{productive}"));
    }
}
#endif
