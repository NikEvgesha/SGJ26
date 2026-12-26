using System;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace LittlePlanet.PlanetSystem
{
    // The shop, first-person glove and remote suit all share the grip origin.
    // Keep the muzzle transform stable even when switching circuits mid-stroke.
    internal sealed class FieldModel : IDisposable
    {
        private static readonly int ModeId=Shader.PropertyToID("_Water");
        private static readonly int RankId=Shader.PropertyToID("_Rank");
        private static readonly int PulseId=Shader.PropertyToID("_Pulse");
        private readonly GameObject kit;
        private readonly Material paint;
        private readonly MeshRenderer[] bodies=new MeshRenderer[4];
        private int attached=-1, level=-1;
        private bool wet;
        private float pulse;
        internal Transform Muzzle { get; }

        internal FieldModel(Transform gun)
        {
            kit=Object.Instantiate(Resources.Load<GameObject>("FieldKit"),gun,false);
            paint=new Material(Resources.Load<Shader>("FieldPaint"));
            foreach (var part in kit.GetComponentsInChildren<MeshRenderer>(true))
            {
                int slot=part.name switch
                {
                    "Burner"=>0, "Lance"=>1, "Water"=>2, "Duo"=>3,
                    _=>throw new InvalidOperationException("Unexpected FieldKit part "+part.name)
                };
                bodies[slot]=part;
                part.gameObject.layer=gun.gameObject.layer;
                part.sharedMaterial=paint;
                part.shadowCastingMode=ShadowCastingMode.Off;
                part.enabled=false;
            }
            Muzzle=new GameObject("Emitter").transform;
            Muzzle.SetParent(gun,false);
            Show(FieldTool.Burner,false,0);
        }

        internal void Show(FieldTool tool,bool water,int rank)
        {
            int next=(int)tool;
            if ((uint)next>=bodies.Length) next=0;
            water=tool==FieldTool.Water || (tool==FieldTool.Duo && water);
            rank=Mathf.Clamp(rank,0,3);
            if (rank!=level)
            {
                level=rank;
                paint.SetFloat(RankId,level);
            }
            if (attached==next && wet==water) return;
            if (attached>=0) bodies[attached].enabled=false;
            bodies[next].enabled=true;
            attached=next;
            wet=water;
            paint.SetFloat(ModeId,water ? 1f : 0f);
            Muzzle.localPosition=tool switch
            {
                FieldTool.Lance=>new Vector3(0,0,.372f),
                FieldTool.Water=>new Vector3(0,0,.275f),
                FieldTool.Duo=>new Vector3(water ? .04f : -.04f,0,.335f),
                _=>new Vector3(0,0,.202f)
            };
        }

        internal void Pulse(float amount)
        {
            amount=Mathf.Clamp01(amount);
            if (pulse==amount) return;
            pulse=amount;
            paint.SetFloat(PulseId,amount);
        }

        public void Dispose()
        {
            Object.Destroy(paint);
            if (kit!=null) Object.Destroy(kit);
            if (Muzzle!=null) Object.Destroy(Muzzle.gameObject);
        }
    }
}
