using System;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace LittlePlanet.PlanetSystem
{
    // Geometry is created once per crew member. Only the local rig follows the camera.
    internal sealed partial class SurfaceGear : IDisposable
    {
        private readonly Transform root, gun;
        private readonly FieldModel model;
        private readonly Mesh spray;
        private readonly MeshRenderer splash;
        private bool wet, selected;
        private FieldTool tool;
        private float draw;
        private readonly LineRenderer beam;
        private readonly Material light;
        private readonly Material drops;
        private readonly CrewSuit suit;
        private readonly Material glove;
        private readonly Color[] glovePalette;
        private SuitStyle? gloveStyle;
        private bool placed;
        private float lastPoseTime;
        internal Vector3 MarkerPosition => root.TransformPoint(Vector3.up*.235f);
        private float bob, crouch;

        internal SurfaceGear(Transform parent,bool local,bool station=false)
        {
            root=new GameObject(local ? "Hand tool" : "Explorer").transform;
            root.SetParent(parent,false);
            if (!local)
            {
                suit=new CrewSuit(root);
                if (station)
                {
                    root.localScale=Vector3.one*StationView.SuitScale;
                    return;
                }
            }

            gun=new GameObject("Field tool").transform;
            gun.SetParent(root,false);
            model=new FieldModel(gun);
            if (local)
            {
                var hand=Object.Instantiate(Resources.Load<GameObject>("SuitGrip"),gun,false);
                glove=new Material(Resources.Load<Shader>("SuitKitPaint"));
                glovePalette=new Color[SuitStyle.ZoneCount];
                hand.GetComponentInChildren<MeshRenderer>().sharedMaterial=glove;
            }
            beam=gun.gameObject.AddComponent<LineRenderer>();
            light=new Material(Resources.Load<Shader>("ThermalBeam"));
            beam.sharedMaterial=light;
            beam.shadowCastingMode=ShadowCastingMode.Off;
            beam.positionCount=12;
            beam.useWorldSpace=true;
            beam.textureMode=LineTextureMode.Stretch;
            beam.numCornerVertices=2;
            var contact=new GameObject("Impact",typeof(MeshFilter),typeof(MeshRenderer));
            contact.transform.SetParent(gun,false);
            splash=contact.GetComponent<MeshRenderer>();
            splash.shadowCastingMode=ShadowCastingMode.Off;
            drops=new Material(light);
            drops.SetFloat("_Impact",1);
            splash.sharedMaterial=drops;
            spray=Spray();
            contact.GetComponent<MeshFilter>().sharedMesh=spray;
            Equip(FieldTool.Burner,false,0);
            Fire(false,default);
        }

        // A small batch of billboards. The jet shader animates each drop in
        // planet space, so there are no particle cameras or persistent trails.
        private static Mesh Spray()
        {
            const int count=24;
            var v=new Vector3[count*4];
            var t=new int[count*6];
            for(int i=0;i<count;i++)
            {
                int a=4*i,b=6*i;
                v[a]=new(-1,-1,i); v[a+1]=new(1,-1,i);
                v[a+2]=new(1,1,i); v[a+3]=new(-1,1,i);
                t[b]=a; t[b+1]=a+1; t[b+2]=a+2;
                t[b+3]=a; t[b+4]=a+2; t[b+5]=a+3;
            }
            return new Mesh{name="Field spray",vertices=v,triangles=t,bounds=new Bounds(Vector3.zero,Vector3.one*6)};
        }

        internal void Equip(FieldTool next,bool water,int rank)
        {
            if (selected && (next!=tool || wet!=water)) draw=next==tool ? .25f : 1;
            selected=true;
            tool=next;
            wet=water;
            model.Show(tool,water,rank);
            float scale=tool==FieldTool.Burner ? .5f : 1;
            beam.startWidth=tool switch {FieldTool.Burner=>.035f,FieldTool.Lance=>.071f,FieldTool.Water=>.052f,_=>.046f};
            beam.endWidth=scale*(wet ? .138f : .245f);
            light.SetFloat("_Water",wet?1:0);
            drops.SetFloat("_Water",wet?1:0);
            drops.SetFloat("_Scale",scale);
        }

        private void Fire(bool on,Vector3 target)
        {
            beam.enabled=splash.enabled=on;
            model.Pulse(on ? .8f+.2f*Mathf.Sin(Time.time*39) : 0);
            if (!on) return;
            var start=model.Muzzle.position;
            var up=root.up;
            var line=target-start;
            var side=Vector3.Cross(line.normalized,up);
            float bend=Mathf.Min(.19f,line.magnitude*.032f);
            for (int i=0;i<beam.positionCount;i++)
            {
                float t=i/(float)(beam.positionCount-1);
                float arc=4*t*(1-t);
                var p=start+t*line;
                if (wet) p+=arc*(bend*up+side*.008f*Mathf.Sin(t*24-Time.time*31));
                else p+=side*arc*.009f*Mathf.Sin(t*13-Time.time*24);
                beam.SetPosition(i,p);
            }
            splash.transform.position=target;
            drops.SetVector("_Up",up);
            drops.SetVector("_Back",-line.normalized);
        }

        internal void Hand(float stride,bool moving,bool trigger,Vector3 target)
        {
            var style=SuitStyle.Current;
            if (!gloveStyle.HasValue || !style.Same(gloveStyle.Value))
            {
                style.Fill(glovePalette);
                glove.SetColorArray("_Cloth",glovePalette);
                gloveStyle=style;
            }
            glove.SetVector("_SuitUp",root.up);
            float space=Vector3.Distance(root.position,target);
            // Keep the first-person muzzle clear of the near edge of a drilled shaft.
            // Scaling around the camera preserves the projection and grip.
            root.localScale=Vector3.one*Mathf.Clamp(space*.65f,.18f,.56f);
            bob=Mathf.Lerp(bob,moving ? .009f : 0,Time.deltaTime*12);
            draw=Mathf.MoveTowards(draw,0,Time.deltaTime*5.6f);
            float kick=trigger ? .005f*(1+Mathf.Sin(Time.time*35)) : 0;
            gun.localPosition=new(.241f+bob*Mathf.Sin(stride),-.116f+bob*Mathf.Cos(stride*2)-draw*.13f,.474f-kick);
            gun.localRotation=Quaternion.Euler(-7+draw*22,-17,-7-draw*13);
            Fire(trigger,target);
        }

        // Use the interpolated model position for floor contact.
        internal Vector3 Position => root.localPosition;

        internal void Visible(bool value)
        {
            if (root.gameObject.activeSelf==value) return;
            root.gameObject.SetActive(value);
            placed=false;
        }

        internal void Place(Vector3 eye,SurfacePose pose,Vector3 target,bool local=false)
        {
            // Snap the first frame after a stall or transfer instead of crossing the terrain.
            if (pose.received-lastPoseTime>.5f || (eye-root.localPosition).sqrMagnitude>16) placed=false;
            lastPoseTime=pose.received;
            var forward=Vector3.ProjectOnPlane(pose.look,pose.up);
            var rotation=Quaternion.LookRotation(forward,pose.up);
            float blend=placed && !local ? 1-Mathf.Exp(-18*Time.deltaTime) : 1;
            var prev=root.localPosition;
            root.localPosition=Vector3.Lerp(prev,eye,blend);
            root.localRotation=Quaternion.Slerp(root.localRotation,rotation,blend);
            var delta=placed ? Vector3.ProjectOnPlane(root.localPosition-prev,pose.up) : Vector3.zero;
            float pitch=Vector3.SignedAngle(forward,pose.look,Vector3.Cross(pose.up,forward));
            crouch=Mathf.Lerp(crouch,pose.crouch,blend);
            suit.Apply(local?SuitStyle.Current:pose.style);
            if (gun!=null && gun.gameObject.activeSelf==pose.usingBall) gun.gameObject.SetActive(!pose.usingBall);
            suit.Pose(delta.magnitude/root.localScale.x,pitch,pose.usingBall ? null : gun,crouch);
            placed=true;
            if (gun!=null) Fire(pose.firing && (local || Time.unscaledTime-pose.received<.24f),target);
        }

        public void Dispose()
        {
            suit?.Dispose();
            Object.Destroy(glove);
            if (root!=null) Object.Destroy(root.gameObject);
            model?.Dispose();
            Object.Destroy(spray);
            Object.Destroy(drops);
            Object.Destroy(light);
        }
    }
}
