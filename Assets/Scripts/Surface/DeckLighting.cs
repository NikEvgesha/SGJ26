using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object=UnityEngine.Object;

namespace LittlePlanet.PlanetSystem
{
    // Only the floor on the current level is polished enough to reflect the crew.
    // Render one reduced view before the observation camera, excluding the floor itself.
    internal sealed class DeckLighting : IDisposable
    {
        private readonly Camera eye,mirror;
        private readonly Material finish;
        private readonly RenderTexture image;
        private readonly VolumeProfile profile;
        private readonly Vector4[] pilots=new Vector4[PlanetSteamSession.PlayerLimit];
        private const int FloorLayer=4; // Water

        internal DeckLighting(Camera camera,MeshRenderer floor)
        {
            eye=camera;
            floor.gameObject.layer=FloorLayer;
            finish=new Material(floor.sharedMaterial);
            floor.sharedMaterial=finish;
            image=new RenderTexture(576,324,24,RenderTextureFormat.DefaultHDR)
            {
                useMipMap=true,autoGenerateMips=true,filterMode=FilterMode.Trilinear,
                name="Deck reflection"
            };
            finish.SetTexture("_ReflectionTex",image);
            var obj=new GameObject("Deck reflection camera");
            obj.transform.SetParent(camera.transform.parent,false);
            mirror=obj.AddComponent<Camera>();
            mirror.enabled=false;
            mirror.targetTexture=image;
            mirror.depth=camera.depth-1;
            mirror.cullingMask=camera.cullingMask & ~(1<<FloorLayer) & ~(1<<5);
            mirror.clearFlags=CameraClearFlags.SolidColor;
            mirror.backgroundColor=new Color(.028f,.084f,.137f);
            mirror.nearClipPlane=.038f;
            mirror.farClipPlane=43;
            mirror.useOcclusionCulling=false;
            mirror.allowMSAA=false;
            mirror.GetUniversalAdditionalCameraData().renderShadows=false;

            var data=eye.GetUniversalAdditionalCameraData();
            data.renderPostProcessing=true;
            data.antialiasing=AntialiasingMode.FastApproximateAntialiasing;
            data.volumeLayerMask=1<<FloorLayer;
            var volume=floor.gameObject.AddComponent<Volume>();
            volume.isGlobal=true;
            profile=ScriptableObject.CreateInstance<VolumeProfile>();
            volume.sharedProfile=profile;
            var bloom=profile.Add<Bloom>();
            bloom.threshold.Override(.99f);
            bloom.intensity.Override(.42f);
            bloom.scatter.Override(.64f);
            var colors=profile.Add<ColorAdjustments>();
            colors.saturation.Override(10);
            colors.contrast.Override(8);
            var vignette=profile.Add<Vignette>();
            vignette.intensity.Override(.174f);
            vignette.smoothness.Override(.46f);
        }

        internal void Refresh(bool closeup,Vector3 pilot,StationCrew crew,bool onFoot)
        {
            pilots[0]=pilot;
            int count=onFoot ? 1 : 0;
            if (crew!=null) count=crew.AppendShadows(pilots,count);
            finish.SetVectorArray("_Pilots",pilots);
            finish.SetInt("_PilotCount",count);
            var t=eye.transform;
            var pos=t.position;
            float h=pos.z>=4 ? 1.08f : 0;
            mirror.enabled=!closeup && pos.y>h+.08f;
            finish.SetFloat("_MirrorHeight",mirror.enabled?h:-10);
            if (!mirror.enabled) return;
            pos.y=2*h-pos.y;
            mirror.transform.SetPositionAndRotation(pos,Quaternion.LookRotation(
                Vector3.Reflect(t.forward,Vector3.up),-Vector3.Reflect(t.up,Vector3.up)));
            mirror.aspect=eye.aspect;
            mirror.fieldOfView=eye.fieldOfView;
            mirror.ResetProjectionMatrix();
            var m=mirror.worldToCameraMatrix;
            var n=m.MultiplyVector(Vector3.up);
            var p=m.MultiplyPoint(new Vector3(0,h+.018f,0));
            mirror.projectionMatrix=mirror.CalculateObliqueMatrix(new Vector4(n.x,n.y,n.z,-Vector3.Dot(n,p)));
        }

        public void Dispose()
        {
            if (mirror!=null) mirror.targetTexture=null;
            image.Release();
            Object.Destroy(image);
            Object.Destroy(finish);
            foreach (var component in profile.components) Object.Destroy(component);
            Object.Destroy(profile);
        }
    }
}
