using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace LittlePlanet.PlanetSystem
{
    // Common parts for the playable deck, the distant hull and the landed shuttle.
    internal class StationModel : IDisposable
    {
        protected readonly Transform root;
        private readonly List<Object> owned=new();
        private readonly Dictionary<Material,List<CombineInstance>> batches=new();
        private readonly Dictionary<PrimitiveType,Mesh> shapes=new();
        protected Material steel, slate, white, amber, glass, cyan, strip, gold;
        protected Matrix4x4 basis=Matrix4x4.identity;

        protected StationModel(Transform parent) => root=parent;

        protected void PaintHull()
        {
            steel=Finish(0x293d54); slate=Finish(0x101f31); white=Finish(0xdce9ef);
            amber=Finish(0xe97827); glass=Finish(0x0b243e); cyan=Finish(0x69daff,1.45f);
            strip=Finish(0xd5f7ff,1.8f); gold=Finish(0xffb45c,1.3f);
        }

        protected void BakeDeck()
        {
            foreach (var pair in batches)
            {
                if (pair.Value.Count==0) continue;
                Mesh mesh=Own(new Mesh {name=pair.Key.name,indexFormat=IndexFormat.UInt32});
                mesh.CombineMeshes(pair.Value.ToArray());
                var part=Render(mesh,pair.Key);
                part.gameObject.AddComponent<MeshCollider>().sharedMesh=mesh;
            }
            batches.Clear();
        }

        // Batch the distant station into one renderer.
        // Vertex RGB stores the finish, alpha stores emission in the range 0..2.
        protected Transform BakeVisual(string name)
        {
            var parts=new List<CombineInstance>();
            var colors=new List<Color32>();
            foreach (var pair in batches)
            {
                var c=pair.Key.color;
                if (QualitySettings.activeColorSpace==ColorSpace.Linear) c=c.linear;
                c.a=pair.Key.GetFloat("_Glow")*.5f;
                Color32 color=c;
                foreach (var piece in pair.Value)
                {
                    parts.Add(piece);
                    for (int i=0;i<piece.mesh.vertexCount;i++) colors.Add(color);
                }
                pair.Value.Clear();
            }
            Mesh mesh=Own(new Mesh {name=name});
            mesh.CombineMeshes(parts.ToArray());
            mesh.SetColors(colors);
            mesh.UploadMeshData(true);
            var paint=Own(new Material(Resources.Load<Shader>("SurfaceKit")));
            paint.EnableKeyword("KIT_PAINTED");
            return Render(mesh,paint);
        }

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
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            return obj.transform;
        }

        protected Material Finish(int rgb,float glow=0)
        {
            var m=Own(new Material(Resources.Load<Shader>("SurfaceKit")) {name="Deck "+rgb.ToString("X6")});
            m.color=new Color32((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,255);
            m.SetFloat("_Glow",glow);
            batches[m]=new List<CombineInstance>();
            return m;
        }

        protected void Part(Material mat,Vector3 position,Vector3 size,Vector3 rotation=default,
            PrimitiveType kind=PrimitiveType.Cube)
        {
            if (!shapes.TryGetValue(kind,out var mesh))
            {
                var temp=GameObject.CreatePrimitive(kind);
                shapes[kind]=mesh=temp.GetComponent<MeshFilter>().sharedMesh;
                temp.SetActive(false);
                Object.Destroy(temp);
            }
            batches[mat].Add(new CombineInstance {mesh=mesh,
                transform=basis*Matrix4x4.TRS(position,Quaternion.Euler(rotation),size)});
        }

        protected Transform CreateShuttle()
        {
            var ship=Own(Object.Instantiate(Resources.Load<GameObject>("Shuttle"),root,false));
            ship.name="Shuttle";
            return ship.transform;
        }
    }
}
