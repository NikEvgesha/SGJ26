#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using Object=UnityEngine.Object;

namespace LittlePlanet.PlanetSystem
{
    internal static class SnowballTests
    {
        private const string Path="Tools/Little Planet/Проверить снежный след";
        [UnityEditor.MenuItem(Path,true)]
        private static bool CanRun() => Application.isPlaying;

        [UnityEditor.MenuItem(Path)]
        internal static void Run()
        {
            if (!Application.isPlaying) throw new InvalidOperationException("Нужен Play Mode");
            var obj=new GameObject("Snow test") { hideFlags=HideFlags.HideAndDontSave };
            try
            {
                obj.transform.position=Vector3.right*500;
                var planet=obj.AddComponent<Planet>();
                planet.enabled=false;
                var tile=PlanetLayout.Grid()[PlanetLayout.Active.Landing];
                var tiles=new[]{new Tile(0,tile.Shape,tile.Center,tile.Corners)};
                var up=tile.Center.normalized;
                const float depth=4.2f;
                var floor=new List<Vector3>{up*PlanetLayout.Datum};
                foreach (var corner in tile.Corners) floor.Add(corner.normalized*PlanetLayout.Datum);
                using var host=new IceVolume(planet,floor,depth,.26f,tiles,0);
                using var guest=new IceVolume(planet,floor,depth,.26f,tiles,0);
                int strokes=0;
                host.Carved+=cut=>{
                    strokes++;
                    foreach (int id in cut.Blocks) guest.Replay(id,cut.Point,cut.Radius,cut.Heat,cut.End);
                };
                var start=floor[0]+up*depth;
                var end=start+Vector3.Cross(up,Vector3.up).normalized*.82f;
                var trail=new IceVolume.SnowTrail();
                float Pass() => host.SweepSnow(trail,start,end,.35f);
                float snow=Pass();
                Check(snow>0 && host.Removed==0,"сбор без плавки");
                using var slow=new IceVolume(planet,floor,depth,.26f,tiles,0);
                var slowTrail=new IceVolume.SnowTrail();
                var previous=start;
                for (int step=1;step<=8;step++)
                {
                    var next=Vector3.Lerp(start,end,step/8f);
                    slow.SweepSnow(slowTrail,previous,next,.35f);
                    previous=next;
                }
                Check(Snapshot(host).SequenceEqual(Snapshot(slow)),"глубина зависит от частоты шагов");
                for (int pass=1;pass<=3;pass++)
                {
                    if (pass>1) Check(Mathf.Approximately(Pass(),snow),"доля снега за проход");
                    Check(Snapshot(host).SequenceEqual(Snapshot(guest)),"след гостя");
                    host.Flush();
                }
                Check(Pass()==0 && strokes==3,"повторный сбор с чистого льда");
                Check(host.SweepSnow(trail,start-up*depth,end-up*depth,.35f)==0,"пещера");
                // Inspect the density records directly. Every deep layer must
                // still match the original ice, even along shared fan edges.
                foreach (int id in host.Modified)
                {
                    using var stream=new MemoryStream();
                    host.WriteBlock(new BinaryWriter(stream),id);
                    stream.Position=4;
                    var r=new BinaryReader(stream);
                    int first=r.ReadUInt16();
                    Check(first>=(IceVolume.Cells-2)*IceVolume.Width*IceVolume.Width,"задет лёд");
                }
                var changed=new HashSet<int>();
                Check(host.Carve(start-up*.72f,1,changed,out var melted,.38f) && melted>0,"плавка после сбора");
                Check(Snapshot(host).SequenceEqual(Snapshot(guest)),"плавка у гостя");
                CheckStack(slow,guest);
                Debug.Log("T10 three passes, speed, depth, cave, replay and snowman passed");
            }
            finally { Object.Destroy(obj); }
        }

        private static void CheckStack(IceVolume host,IceVolume guest)
        {
            // Create the base last. A joining client then receives the head
            // before either of its supports, just as in an older save.
            var foot=Vector3.up*150;
            var pose=new SurfacePose { up=Vector3.up,height=150,look=Vector3.forward };
            var center=foot+Vector3.forward*1.25f;
            var updates=new HashSet<int>();
            using var stream=new MemoryStream();
            using var w=new BinaryWriter(stream);
            for (int i=0;i<3;i++)
            {
                w.Write(IceVolume.BallRecord+i);
                w.Write(i==2 ? 0f : i==0 ? -1f : 1f);
                w.Write(center.y);
                w.Write(center.z);
                w.Write(.21f+i*.08f);
                w.Write((byte)IceVolume.BallMode.Free);
            }
            void Load(IceVolume volume)
            {
                stream.Position=0;
                var r=new BinaryReader(stream);
                while (stream.Position<stream.Length) volume.ReadBlock(r,true);
            }
            Load(host);
            void Aim(Vector3 pos) => pose.look=(pos-pose.Eye).normalized;
            for (int i=1;i>=0;i--)
            {
                Aim(center+Vector3.right*(i==0 ? -1 : 1)+Vector3.up*.25f);
                Check(host.HandleBall(1,pose,true,updates,i),"поднять шар");
                Aim(center+Vector3.up*.3f);
                Check(host.HandleBall(1,pose,true,updates,i+1),"поставить на опору");
                Check(host.AimedTop(pose)==i,"выбор верхнего шара через основание");
            }
            stream.SetLength(0);
            Check(updates.Count==2,"повторная отправка неподвижного основания");
            foreach (int id in host.Modified) host.WriteBlock(w,id);
            Load(guest);
            Check(guest.AimedTop(pose)==0,"загрузка снеговика");
            var crew=new Dictionary<ulong,SurfacePose>();
            guest.DrawBalls(1,pose,crew);
            Check(guest.HandleBall(1,pose,true,updates,0),"снять голову");
            var head=guest.ControlledBall(1);
            Check(head.face && head.face.activeSelf,"лицо у собранного снеговика");
            guest.DrawBalls(1,pose,crew);
            Check(!head.face.activeSelf && head.below<0,"лицо осталось у снятого шара");
            Check(!guest.HandleBall(2,pose,true,updates,0) && guest.AimedTop(pose)==1,
                "запоздавшая команда второго игрока");
            Check(guest.HandleBall(2,pose,true,updates,1) && guest.AimedTop(pose)==2,"снять средний шар");
        }

        internal static byte[] Snapshot(IceVolume volume)
        {
            using var stream=new MemoryStream();
            using var w=new BinaryWriter(stream);
            foreach (int id in volume.Modified.OrderBy(x=>x)) volume.WriteBlock(w,id);
            return stream.ToArray();
        }

        private static void Check(bool ok,string detail)
        {
            if (!ok) throw new InvalidOperationException("T10 "+detail);
        }
    }
}
#endif
