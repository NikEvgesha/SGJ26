#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using Object=UnityEngine.Object;

namespace LittlePlanet.PlanetSystem
{
    // One tile of the authored map, in a private patch far outside the play area.
    // The temporary planet never starts its generator or attaches to an expedition.
    internal static class FirstTreeTests
    {
        private const string Path="Tools/Little Planet/Проверить первое дерево";
        private const float Thickness=4.2f, Tick=.05f;

        [UnityEditor.MenuItem(Path,true)]
        private static bool CanRun() => Application.isPlaying;

        [UnityEditor.MenuItem(Path)]
        internal static void Run()
        {
            Check(Application.isPlaying,"запустите Play Mode");
            var map=PlanetLayout.Active;
            string revision=map.Revision;
            var grid=PlanetLayout.Grid();
            var heights=map.BuildHeights(grid);
            var landing=grid[map.Landing];
            Vector3 Bed(Vector3 point)
            {
                var normal=point.normalized;
                return normal*(PlanetLayout.Datum+heights[normal]);
            }
            var floor=new List<Vector3>{Bed(landing.Center)};
            foreach (var corner in landing.Corners) floor.Add(Bed(corner));
            var tiles=new[]{new Tile(0,landing.Shape,landing.Center,landing.Corners)};
            var dummy=new GameObject("First tree test") { hideFlags=HideFlags.HideAndDontSave };
            try
            {
                dummy.transform.position=Vector3.right*500;
                var planet=dummy.AddComponent<Planet>();
                planet.enabled=false;
                Check(!planet.OnSurface && !dummy.GetComponent<SurfaceSession>(),"создана игровая сессия");
                IceVolume Patch(float highWater=0)
                {
                    planet.BiomassKg=0;
                    return new IceVolume(planet,floor,Thickness,Mathf.Sin(PlanetLayout.Latitude*Mathf.Deg2Rad),tiles,highWater);
                }
                var lab=new CrewResearch();
                var water=new HeatTool(lab.Value(Research.WaterRadius),lab.Value(Research.WaterReach),
                    lab.Value(Research.WaterPower)/100);
                var hit=floor[0];
                var changed=new HashSet<int>();
                void Open(IceVolume ice,float radius)
                {
                    for (int level=14;level>=0;level--)
                        ice.Carve(hit+hit.normalized*(Thickness*level/14),2,changed,out _,radius);
                    ice.Flush();
                    Physics.SyncTransforms();
                    changed.Clear();
                }
                void Spray(IceVolume ice,int ticks,int jets)
                {
                    for (int i=0;i<ticks;i++)
                    {
                        for (int player=0;player<jets;player++) ice.Irrigate(hit,Tick,changed,water);
                        ice.Flush();
                    }
                }

                using (var coast=Patch(hit.magnitude+1f))
                {
                    Open(coast,1.55f);
                    Spray(coast,80,1);
                    Check(planet.BiomassKg>0 && coast.TreeProgress==0,"единственное дерево затопит при подъёме воды");
                }
                using (var shaft=Patch())
                {
                    Open(shaft,.37f);
                    Spray(shaft,100,1);
                    Check(planet.BiomassKg>0 && !shaft.TryGetTree(out _),"дерево не помещается в узкую шахту");
                    Check(!OrbitalMelt.HasTree(shaft.CaptureGlobe()),"ложная метка в узкой шахте");
                }
                foreach (int jets in new[]{1,3})
                {
                    byte[] young,full,globe,tree,legacy;
                    float mass,progress,partialMass;
                    Vector3 root;
                    using (var host=Patch())
                    {
                        Open(host,1.55f);
                        Check(!host.TryGetTree(out _) && !OrbitalMelt.HasTree(host.CaptureGlobe()),"рост без воды");
                        Spray(host,27/jets,jets);
                        Check(host.TryGetTree(out root) && Vector3.Distance(hit,root)<water.Radius,"место саженца");
                        progress=host.TreeProgress;
                        Check(progress>0 && progress<1,"пропущена стадия роста");
                        Check(!OrbitalMelt.HasTree(host.CaptureGlobe()),"метка цветения раньше срока");
                        young=Save(host);
                        partialMass=planet.BiomassKg;
                        changed.Clear();
                        Spray(host,100,jets);
                        Check(changed.Contains(int.MinValue),"нет обновления дерева в потоке полива");
                        Check(host.Modified.Count(id=>id==int.MinValue)==1,"количество деревьев");
                        Check(host.TreeProgress>=.999f && SameRoot(host,root),"дерево не выросло или переместилось");
                        globe=host.CaptureGlobe();
                        Check(OrbitalMelt.HasTree(globe),"нет дерева на орбите");
                        full=Save(host);
                        tree=Save(host,id=>id==int.MinValue);
                        legacy=Save(host,id=>id!=int.MinValue);
                        mass=planet.BiomassKg;
                        Spray(host,20,jets);
                        Check(Mathf.Abs(planet.BiomassKg-mass)<.001f && SameRoot(host,root),"повторная награда");
                    }
                    using (var guest=Patch())
                    {
                        var bad=(byte[])tree.Clone();
                        // The first int after the record key is the source block.
                        Buffer.BlockCopy(BitConverter.GetBytes(-1),0,bad,sizeof(int),sizeof(int));
                        bool rejected=false;
                        try { Apply(guest,bad,false); }
                        catch (InvalidDataException) { rejected=true; }
                        Check(rejected && guest.TreeProgress==0,"некорректная запись дерева");
                        // In a multi-packet baseline the anchor alone has no ground to grow on.
                        Apply(guest,tree,false);
                        Check(!guest.TryGetTree(out _),"дерево без почвы");
                        Apply(guest,full,false);
                        Apply(guest,full,false);
                        Apply(guest,young,false);
                        Check(SameRoot(guest,root) && guest.TreeProgress>=.999f,"позднее подключение");
                        Check(Mathf.Abs(planet.BiomassKg-mass)<.001f,"дублирование биомассы");
                        Check(globe.SequenceEqual(guest.CaptureGlobe()),"карты гостя и хоста различаются");
                        guest.ResetIrrigation();
                        Check(!guest.TryGetTree(out _) && guest.TreeProgress==0,"сброс снимка");
                        Apply(guest,legacy,false);
                        Check(!guest.TryGetTree(out _) && !OrbitalMelt.HasTree(guest.CaptureGlobe()),"старый мир");
                        Spray(guest,100,1);
                        Check(guest.TryGetTree(out _) && guest.TreeProgress>=.999f,"рост на политой почве");
                        Check(Mathf.Abs(planet.BiomassKg-mass)<.001f,"повторная награда на старом участке");
                    }
                    using (var restored=Patch())
                    {
                        planet.BiomassKg=partialMass;
                        Apply(restored,young,true);
                        Check(SameRoot(restored,root) && Mathf.Abs(restored.TreeProgress-progress)<.001f,
                            "восстановление саженца");
                        Spray(restored,100,jets);
                        Check(SameRoot(restored,root) && restored.TreeProgress>=.999f,"рост после загрузки");
                        Check(Mathf.Abs(planet.BiomassKg-mass)<.001f,"биомасса после загрузки");
                        Check(globe.SequenceEqual(restored.CaptureGlobe()),"метка после загрузки");
                    }
                    Debug.Log($"Первое дерево · струй {jets}, корень {root:F3}, биомасса {mass:F3} кг, снимок {full.Length} байт");
                }
            }
            finally
            {
                dummy.SetActive(false);
                Object.Destroy(dummy);
            }
            Check(revision==map.Revision,"изменение карты");
            Debug.Log("Проверка первого дерева пройдена.");
        }

        private static bool SameRoot(IceVolume ice,Vector3 root) =>
            ice.TryGetTree(out var foot) && (foot-root).sqrMagnitude<.000001f;

        private static byte[] Save(IceVolume ice,Func<int,bool> include=null)
        {
            using var stream=new MemoryStream();
            using var writer=new BinaryWriter(stream);
            foreach (int id in ice.Modified)
                if (include==null || include(id)) ice.WriteBlock(writer,id);
            return stream.ToArray();
        }

        private static void Apply(IceVolume ice,byte[] snapshot,bool restoring)
        {
            using var stream=new MemoryStream(snapshot);
            using var reader=new BinaryReader(stream);
            while (stream.Position<stream.Length) ice.ReadBlock(reader,restoring);
            ice.Flush();
            Physics.SyncTransforms();
        }

        private static void Check(bool condition,string message)
        {
            if (!condition) throw new InvalidOperationException("Первое дерево · "+message);
        }
    }
}
#endif
