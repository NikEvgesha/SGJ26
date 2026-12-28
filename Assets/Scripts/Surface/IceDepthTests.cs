#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;

namespace LittlePlanet.PlanetSystem
{
    internal sealed partial class IceVolume
    {
        [UnityEditor.MenuItem("Tools/Little Planet/Проверить глубину льда")]
        internal static void CheckIceDepth()
        {
            if (!Application.isPlaying) throw new InvalidOperationException("Нужен Play Mode");
            var obj=new GameObject("Depth test") { hideFlags=HideFlags.HideAndDontSave };
            try
            {
                obj.transform.position=Vector3.left*500;
                var proxy=obj.AddComponent<Planet>();
                proxy.enabled=false;
                var tile=PlanetLayout.Grid()[PlanetLayout.Active.Landing];
                var tiles=new[]{new Tile(0,tile.Shape,tile.Center,tile.Corners)};
                var up=tile.Center.normalized;
                var floor=new List<Vector3>{up*PlanetLayout.Datum};
                foreach (var corner in tile.Corners) floor.Add(corner.normalized*PlanetLayout.Datum);
                using var ice=new IceVolume(proxy,floor,4.2f,1,tiles,0);
                ice.CheckProfile(floor[0],up);
                Debug.Log("T12 snow, depth, settlement, migration and volume passed");
            }
            finally { Object.Destroy(obj); }
        }

        private void CheckProfile(Vector3 bed,Vector3 up)
        {
            static void Check(bool ok,string message)
            {
                if (!ok) throw new InvalidOperationException("Ice depth: "+message);
            }
            Check(Cells==14 && Mathf.Approximately(snowDepth,.42f),"profile");
            Check(Mathf.Approximately(layerHeight[1],.075f) &&
                Mathf.Approximately(layerHeight[Cells],4.125f),"bounds");
            var start=bed+up*thickness;
            var trail=new SnowTrail();
            for (int pass=1;pass<=3;pass++)
            {
                Check(SweepSnow(trail,start,start,.33f)>0,"snow");
                int z=Cells-pass;
                var field=edits[0].field;
                float density=field[z*Slab];
                float surface=Mathf.Lerp(layerHeight[z],layerHeight[z+1],density/(density-field[(z+1)*Slab]));
                Check(Mathf.Abs(thickness-surface-.14f*pass)<.001f,"track depth");
            }

            var column=edits[0].field;
            for (int z=1;z<=Cells;z++) column[z*Slab]=(short)(z==7 ? 300 : -300);
            var crew=new Dictionary<ulong,SurfacePose>();
            Check(!CompactColumn(0,0,1<<7,new SurfacePose{up=up,height=bed.magnitude},crew)
                && column[7*Slab]>0 && column[Slab]<0,"player protection");
            Check(CompactColumn(0,0,1<<7,default,crew) && column[Slab]>0 &&
                column[2*Slab]>0 && column[3*Slab]>0 && column[4*Slab]<0 && column[7*Slab]<0,"settlement");

            Removed=10;
            UpgradeDepth();
            Check(Math.Abs(Removed-20)<.001,"migration");
            Removed=0;
            foreach (var part in edits.Values) intact.CopyTo(part.field,0);
            Carve(start,2,new HashSet<int>(),out var melted,30);
            Check(Math.Abs(melted/totalVolume-1)<.0001,"full tile volume");
        }
    }
}
#endif
