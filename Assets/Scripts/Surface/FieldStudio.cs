using System;
using UnityEngine;
using Object=UnityEngine.Object;

namespace LittlePlanet.PlanetSystem
{
    // One isolated rig for the four hotbar thumbnails and the inspection stage.
    // Only a changed model or camera angle needs a new render.
    internal sealed class FieldStudio : IDisposable
    {
        private static readonly Vector3[] Centres={
            new(0,-.065f,.067f),new(0,-.042f,.137f),new(0,-.035f,.09f),new(0,-.04f,.116f)};
        private static readonly float[] Sizes={.39f,.610f,.59f,.596f};
        private readonly Camera eye;
        private readonly Transform pivot;
        private readonly FieldModel model;
        private readonly RenderTexture[] shots=new RenderTexture[5];
        private readonly int[] levels={-1,-1,-1,-1,-1};
        private FieldTool inspected;
        private float angle,elevation;
        private bool circuit;

        internal FieldStudio(Transform parent)
        {
            pivot=new GameObject("Equipment studio").transform;
            pivot.SetParent(parent,false);
            pivot.localPosition=new Vector3(0,-2500,0);
            model=new FieldModel(pivot);
            eye=new GameObject("Inspection camera").AddComponent<Camera>();
            eye.transform.SetParent(pivot,false);
            eye.enabled=false;
            eye.allowHDR=false;
            eye.useOcclusionCulling=false;
            eye.cullingMask=1;
            eye.orthographic=true;
            eye.nearClipPlane=.05f;
            eye.farClipPlane=3;
            eye.clearFlags=CameraClearFlags.SolidColor;
            eye.backgroundColor=Color.clear;
            pivot.gameObject.SetActive(false);
        }

        internal RenderTexture Icon(FieldTool tool,int rank)
        {
            int slot=(int)tool;
            if (levels[slot]!=rank || shots[slot]==null || !shots[slot].IsCreated())
                Render(slot,tool,tool==FieldTool.Water,rank,16,10);
            return shots[slot];
        }

        internal RenderTexture Inspect(FieldTool tool,bool water,int rank,float yaw,float pitch)
        {
            if (shots[4]==null || !shots[4].IsCreated() || levels[4]!=rank || inspected!=tool ||
                circuit!=water || angle!=yaw || elevation!=pitch)
            {
                Render(4,tool,water,rank,yaw,pitch);
                inspected=tool; circuit=water; angle=yaw; elevation=pitch;
            }
            return shots[4];
        }

        private void Render(int slot,FieldTool tool,bool water,int rank,float yaw,float pitch)
        {
            int width=slot==4?1120:256,height=slot==4?700:160;
            var target=shots[slot]??=new RenderTexture(width,height,0,RenderTextureFormat.ARGB32)
                {name="Tool inspection",useMipMap=true,filterMode=FilterMode.Trilinear};
            var tmp=RenderTexture.GetTemporary(width,height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Default,4);
            var old=RenderTexture.active;
            try
            {
                pivot.gameObject.SetActive(true);
                model.Show(tool,water,rank);
                model.Pulse(.21f);
                var axis=Quaternion.Euler(pitch,270-yaw,0);
                eye.transform.localPosition=Centres[(int)tool]-axis*Vector3.forward;
                eye.transform.localRotation=axis;
                // Leave headroom for the grip as it swings towards the camera.
                float tilt=Mathf.InverseLerp(12,30,Mathf.Abs(pitch));
                eye.orthographicSize=Sizes[(int)tool]*(tool==FieldTool.Burner ? .371f : .301f)
                    *(1+tilt*.19f);
                eye.targetTexture=tmp;
                eye.aspect=(float)width/height;
                eye.Render();
                Graphics.Blit(tmp,target);
                levels[slot]=rank;
            }
            finally
            {
                eye.targetTexture=null;
                pivot.gameObject.SetActive(false);
                RenderTexture.active=old;
                RenderTexture.ReleaseTemporary(tmp);
            }
        }

        public void Dispose()
        {
            foreach(var rt in shots) if (rt!=null) { rt.Release(); Object.Destroy(rt); }
            model.Dispose();
            if (pivot!=null) Object.Destroy(pivot.gameObject);
        }
    }
}
