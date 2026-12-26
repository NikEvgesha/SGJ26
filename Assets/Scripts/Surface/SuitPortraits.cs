using System;
using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;

namespace LittlePlanet.PlanetSystem
{
    // Reuse one camera and one rig. Only the resulting stills are kept while browsing.
    internal sealed class SuitPortraits : IDisposable
    {
        private readonly Camera camera;
        private readonly Transform model;
        private readonly CrewSuit outfit;
        private readonly Dictionary<int,(SuitStyle style,bool back,RenderTexture image)> cache=new();

        internal SuitPortraits(Transform parent)
        {
            var studio=new GameObject("Kit photographs").transform;
            studio.SetParent(parent,false);
            studio.localPosition=new Vector3(0,-1500,0);
            model=new GameObject("Sample").transform;
            model.SetParent(studio,false);
            model.localScale=Vector3.one*(1.6056f/PlanetIce.EyeHeight);
            model.localPosition=Vector3.up*1.6056f;
            outfit=new CrewSuit(model);
            camera=new GameObject("Outfit camera").AddComponent<Camera>();
            camera.transform.SetParent(studio,false);
            camera.enabled=false;
            camera.orthographic=true;
            camera.useOcclusionCulling=false;
            camera.nearClipPlane=.05f;
            camera.farClipPlane=6;
            camera.clearFlags=CameraClearFlags.SolidColor;
            camera.backgroundColor=Color.clear;
            camera.allowHDR=false;
            camera.cullingMask=1;
            studio.gameObject.SetActive(false);
        }

        internal RenderTexture Photo(int key,SuitStyle style,int part=-1,bool back=false)
        {
            bool found=cache.TryGetValue(key,out var entry);
            if (found && entry.style.Same(style) && entry.back==back && entry.image.IsCreated()) return entry.image;
            bool full=part<0;
            int w=full?272:208,h=full?560:160;
            var image=found ? entry.image : new RenderTexture(w,h,0,RenderTextureFormat.ARGB32)
                {name="Suit portrait",useMipMap=true,autoGenerateMips=true,filterMode=FilterMode.Trilinear};
            var rt=RenderTexture.GetTemporary(w,h,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Default,4);
            var old=RenderTexture.active;
            try
            {
                model.parent.gameObject.SetActive(true);
                model.localRotation=Quaternion.Euler(0,back || part==3 ? 19 : part==2 ? 148 : 163,0);
                outfit.Apply(style,part);
                outfit.Pose(0,0,null,0);
                (float y,float radius)=part switch
                {
                    0=>(1.65f,.24f),
                    1=>(.936f,.603f),
                    2=>(.207f,.276f),
                    3=>style.Item(3)==20 ? (1.39f,.263f) : (1.296f,.171f),
                    _=>(.933f,.984f)
                };
                camera.transform.localPosition=new Vector3(part==3 ? -.025f : 0,y,-3);
                camera.orthographicSize=radius;
                camera.targetTexture=rt;
                camera.aspect=(float)w/h;
                camera.Render();
                Graphics.Blit(rt,image);
                cache[key]=(style,back,image);
                return image;
            }
            finally
            {
                camera.targetTexture=null;
                model.parent.gameObject.SetActive(false);
                RenderTexture.active=old;
                RenderTexture.ReleaseTemporary(rt);
            }
        }

        public void Dispose()
        {
            foreach(var entry in cache.Values)
            {
                entry.image.Release();
                Object.Destroy(entry.image);
            }
            cache.Clear();
            outfit.Dispose();
            if (model!=null) Object.Destroy(model.parent.gameObject);
        }
    }
}
