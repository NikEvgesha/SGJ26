using System;
using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;

namespace LittlePlanet.PlanetSystem
{
    // Common parts for the playable deck, the distant hull and the landed shuttle.
    internal class StationModel : IDisposable
    {
        protected readonly Transform root;
        private readonly List<Object> owned=new();
        protected StationModel(Transform parent) => root=parent;

        protected T Own<T>(T obj) where T:Object { owned.Add(obj); return obj; }
        public virtual void Dispose()
        {
            foreach(var obj in owned) Object.Destroy(obj);
        }

        protected Transform Render(Mesh mesh,Material mat)
        {
            var obj=new GameObject(mesh.name);
            obj.transform.SetParent(root,false);
            obj.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=obj.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=mat;
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            return obj.transform;
        }

        protected Transform Habitat(string resource,bool collision)
        {
            var obj=Own(Object.Instantiate(Resources.Load<GameObject>(resource),root,false));
            var enamel=Own(new Material(Resources.Load<Shader>("HabitatPaint")));
            enamel.SetFloat("_Site",resource=="Habitat" ? 0 : resource=="HabitatPod" ? 1 : 2);
            foreach (var part in obj.GetComponentsInChildren<MeshRenderer>())
            {
                part.sharedMaterial=enamel;
                if (collision && part.name!="Inlay")
                    part.gameObject.AddComponent<MeshCollider>().sharedMesh=part.GetComponent<MeshFilter>().sharedMesh;
            }
            return obj.transform;
        }

        protected Transform CreateShuttle()
        {
            var ship=Habitat("HabitatPod",false);
            ship.name="Shuttle";
            return ship;
        }
    }
}
