#if UNITY_EDITOR
using System;
using UnityEngine;
using Object=UnityEngine.Object;

namespace LittlePlanet.PlanetSystem
{
    internal static class LandingSitesTests
    {
        private static void Check(bool ok,string message)
        {
            if (!ok) throw new InvalidOperationException("Landing sites: "+message);
        }

        [UnityEditor.MenuItem("Tools/Little Planet/Проверить точки высадки")]
        internal static void Run()
        {
            var source=Resources.Load<PlanetLayout>("PlanetLayout");
            string revision=source.Revision;
            var copy=source.CopyAtRadius(120);
            try
            {
                // Only enforce the shipping route on the unedited 120 m control.
                bool original=copy.Revision=="2634a24d5992d8c754f2cf1ed833cb77";
                foreach (int radius in PlanetLayout.TrialRadii)
                {
                    var host=source.CopyAtRadius(radius);
                    var guest=source.CopyAtRadius(radius);
                    try { CheckMap(host,guest,original); }
                    finally { Object.DestroyImmediate(host); Object.DestroyImmediate(guest); }
                }

                var grid=PlanetLayout.Grid(copy.MapRadius);
                for (int i=0;i<grid.Count;i++) copy.SetHeight(i,1);
                copy.SetWaterRadius(copy.MapDatum);
                var dry=LandingSites.For(copy);
                Check(dry.BaseCount==4 && dry.HasPoles,"flat custom map");
                copy.SetHeight(dry.Tile(1),PlanetLayout.MinHeight);
                copy.SetHeight(dry.Tile(LandingSites.North),PlanetLayout.MinHeight);
                var moved=LandingSites.For(copy);
                Check(!ReferenceEquals(moved,dry) && moved.HasPoles && moved.Tile(1)!=dry.Tile(1) &&
                    moved.Tile(LandingSites.North)!=dry.Tile(LandingSites.North),"flooded anchor");
                foreach (var tile in grid)
                    if (tile.Center.normalized.y<-.86f) copy.SetHeight(tile.Index,PlanetLayout.MinHeight);
                var partial=LandingSites.For(copy);
                Check(!partial.HasPoles && partial.Count==4 && partial.BaseCount==4,"southern ocean");
                copy.SetLanding(moved.Tile(2));
                copy.SetHeight(copy.Landing,3);
                copy.SetWaterRadius(copy.MapDatum+1.5f);
                var island=LandingSites.For(copy);
                Check(island.Count==1 && island.Tile(0)==copy.Landing,"isolated custom base");
            }
            finally { Object.DestroyImmediate(copy); }
            Check(source.Revision==revision,"modified source asset");
            Debug.Log("Проверены места высадки, оба полюса, опоры челнока, пять радиусов и затопление площадок.");
        }

        private static void CheckMap(PlanetLayout map,PlanetLayout guest,bool original)
        {
            float r=map.MapRadius;
            var grid=PlanetLayout.Grid(r);
            var heights=map.BuildHeights(grid);
            var host=LandingSites.For(map,grid,heights);
            var other=LandingSites.For(guest);
            Check(ReferenceEquals(host,LandingSites.For(map)) && !ReferenceEquals(host,other),"map cache");
            Check(host.Count==other.Count && host.Tile(0)==map.Landing,$"base R{r}");
            if (original)
            {
                Check(host.BaseCount==4 && host.HasPoles,$"missing routes R{r}");
                Check(host.Tile(LandingSites.North)==765 && host.Tile(LandingSites.South)==1765,$"polar routes R{r}");
                var lake=grid[2154].Center.normalized;
                var start=host.Normal(1);
                float seconds=Vector3.Angle(start,lake)*Mathf.Deg2Rad*(r+4.2f)/
                    (SurfaceSession.WalkSpeed*FpsInput.Speed(true,0,1));
                Check(map.Wet(2154) && seconds>4 && seconds<6.2f,$"lake approach R{r}");
                Check(Vector3.Dot(host.Look(1),Vector3.ProjectOnPlane(lake,start).normalized)>.999f,"lake bearing");
            }
            for (int site=0;site<host.Count;site++)
            {
                int tile=host.Tile(site);
                var up=host.Normal(site);
                var forward=host.Forward(site);
                var look=host.Look(site);
                Check(tile==other.Tile(site) && Vector3.Dot(up,other.Normal(site))>.99999f &&
                    Vector3.Dot(forward,other.Forward(site))>.99999f && Vector3.Dot(look,other.Look(site))>.99999f,
                    $"guest mismatch R{r}, site {site}");
                Check(!string.IsNullOrEmpty(host.Name(site)) && host.Description(site).Length<=44,"route label");
                bool polar=site>=host.BaseCount;
                var axis=site==LandingSites.North ? Vector3.up : Vector3.down;
                if (polar)
                {
                    Check(Vector3.Dot(axis,up)>.906f,"polar latitude");
                    Check(Vector3.Dot(look,Vector3.ProjectOnPlane(axis,up).normalized)>.999f,"polar bearing");
                }
                if (site==0) continue; // Authored base is preserved even on edited maps.
                for (int i=0;i<site;i++) Check(Vector3.Dot(host.Normal(i),up)<=.91f,"overlapping regions");
                var pad=LandingSites.PadNormal(up,forward,r);
                var rotation=LandingSites.PadRotation(up,forward,pad);
                Ground(pad,polar);
                float min=float.MaxValue,max=0;
                for (int side=-1;side<=1;side+=2)
                for (int end=-1;end<=1;end+=2)
                {
                    var p=(pad*r+LandingSites.Leg(rotation,side,end)).normalized;
                    float d=Ground(p,polar)*Vector3.Dot(p,pad);
                    min=Mathf.Min(min,d);
                    max=Mathf.Max(max,d);
                }
                Check(max-min<.201f,$"foot spread R{r}, site {site}");
                for (int slot=0;slot<PlanetSteamSession.PlayerLimit;slot++)
                {
                    var p=LandingSites.Slot(up,look,slot,r);
                    Ground(p,polar);
                    Check((p-pad).sqrMagnitude*r*r>16,"spawn under shuttle");
                    for (int i=0;i<slot;i++)
                        Check((p-LandingSites.Slot(up,look,i,r)).sqrMagnitude*r*r>1,"spawn overlap");
                }
            }

            // Independent ray/triangle intersection against the whole layout.
            // This deliberately bypasses the runtime nearest-fan search.
            Vector3 Bed(Vector3 p) => p*(map.MapDatum+heights[p]);
            float Ground(Vector3 p,bool polar)
            {
                Check(polar ? Mathf.Abs(p.y)>.866f : Mathf.Abs(p.y)<Mathf.Sin(PlanetLayout.Latitude*Mathf.Deg2Rad),
                    "landing latitude");
                foreach (var tile in grid)
                {
                    if (Vector3.Dot(tile.Center,p)<.99f*r) continue;
                    var a=Bed(tile.Center.normalized);
                    var ab=Bed(tile.Corners[^1].normalized)-a;
                    foreach (var corner in tile.Corners)
                    {
                        var ac=Bed(corner.normalized)-a;
                        var normal=Vector3.Cross(ab,ac);
                        float d=Vector3.Dot(normal,a)/Vector3.Dot(normal,p);
                        var offset=p*d-a;
                        float u=Vector3.Dot(Vector3.Cross(offset,ac),normal)/normal.sqrMagnitude;
                        float v=Vector3.Dot(Vector3.Cross(ab,offset),normal)/normal.sqrMagnitude;
                        if (u>=-.0001f && v>=-.0001f && u+v<=1.0001f)
                        {
                            Check(Vector3.Dot(normal.normalized,p)>.906f && d>map.WaterRadius+.419f,"wet or steep");
                            return d;
                        }
                        ab=ac;
                    }
                }
                throw new InvalidOperationException("Missing ground triangle");
            }
        }
    }
}
#endif
