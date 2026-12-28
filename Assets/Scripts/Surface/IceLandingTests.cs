#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;

namespace LittlePlanet.PlanetSystem
{
    internal static class IceLandingTests
    {
        private const string Path="Tools/Little Planet/Проверить опору после высадки";

        [UnityEditor.MenuItem(Path,true)]
        private static bool CanRun() => Application.isPlaying;

        [UnityEditor.MenuItem(Path)]
        internal static void Run()
        {
            if (!Application.isPlaying) throw new InvalidOperationException("Нужен Play Mode");
            var obj=new GameObject("Landing test") { hideFlags=HideFlags.HideAndDontSave };
            try
            {
                obj.transform.position=Vector3.right*500;
                var proxy=obj.AddComponent<Planet>();
                proxy.enabled=false;
                var tile=PlanetLayout.Grid()[PlanetLayout.Active.Landing];
                var tiles=new[]{new Tile(0,tile.Shape,tile.Center,tile.Corners)};
                var up=tile.Center.normalized;
                var floor=new List<Vector3>{up*PlanetLayout.Datum};
                foreach (var corner in tile.Corners) floor.Add(corner.normalized*PlanetLayout.Datum);
                const float depth=4.2f;
                using var ice=new IceVolume(proxy,floor,depth,1,tiles,0);
                var contact=up*(PlanetLayout.Datum+depth);
                var side=Vector3.Cross(up,Vector3.up).normalized;
                var changed=new HashSet<int>();
                // A cut on one side rebuilds the shared mesh of the uncut side.
                // Reproduce restoring in the hub, then visit the planet twice.
                for (int visit=0;visit<2;visit++)
                {
                    obj.SetActive(false);
                    if (visit==0)
                    {
                        if (!ice.Carve(contact+side,1,changed,out _,.45f))
                            throw new InvalidOperationException("Test cut missed ice");
                        ice.RestoreMeshes(double.PositiveInfinity);
                    }
                    obj.SetActive(true);
                    ice.RestoreColliders();
                    Physics.SyncTransforms();
                    foreach (var collider in obj.GetComponentsInChildren<MeshCollider>())
                    {
                        if ((IceVolume.Mask & (1<<collider.gameObject.layer))==0) continue;
                        var mesh=collider.GetComponent<MeshFilter>().sharedMesh;
                        if (mesh.vertexCount>0 && mesh.GetIndexCount(0)>0 && collider.sharedMesh!=mesh)
                            throw new InvalidOperationException("Missing ice collider: "+collider.name);
                    }
                    var origin=obj.transform.TransformPoint(contact-side+up);
                    if (!Physics.Raycast(origin,-up,2,IceVolume.Mask,QueryTriggerInteraction.Ignore))
                        throw new InvalidOperationException("Missing support after landing");
                }
                Debug.Log("Ice support after restoring and revisiting passed");
            }
            finally { Object.Destroy(obj); }
        }
    }
}
#endif
