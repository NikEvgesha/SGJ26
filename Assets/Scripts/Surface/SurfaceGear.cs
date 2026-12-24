using System;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace LittlePlanet.PlanetSystem
{
    // Geometry is created once per crew member. Only the local rig follows the camera.
    internal sealed class SurfaceGear : IDisposable
    {
        private readonly Transform root, gun, lanceBody, burnerBody, lanceTip, burnerTip, tip;
        private Transform muzzle;
        private readonly LineRenderer beam;
        private readonly Material light;
        private readonly Material shell, trim, orange, hot;
        private readonly CrewSuit suit;
        private bool placed;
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

            var shader=Resources.Load<Shader>("SurfaceKit");
            Material Finish(Color color) => new Material(shader){color=color};
            shell=Finish(new Color(.84f,.9f,.93f));
            trim=Finish(new Color(.115f,.16f,.21f));
            orange=Finish(new Color(1,.43f,.09f));
            hot=Finish(new Color(1,.54f,.12f));
            hot.SetFloat("_Glow",2);
            gun=new GameObject("Burner").transform;
            gun.SetParent(root,false);

            lanceBody=new GameObject("Thermal lance").transform;
            lanceBody.SetParent(gun,false);
            burnerBody=new GameObject("Pocket burner").transform;
            burnerBody.SetParent(gun,false);
            var body=lanceBody;
            Transform Tube(float z,float diameter,float length,Material m)
            {
                var t=Part(body,PrimitiveType.Cylinder,new(0,0,z),new(diameter,length/2,diameter),m);
                t.localRotation=Quaternion.Euler(90,0,0);
                return t;
            }
            Tube(.03f,.149f,.25f,trim);
            Tube(.042f,.158f,.148f,shell);
            Tube(-.045f,.168f,.031f,orange);
            Tube(.124f,.162f,.022f,trim);
            Tube(.153f,.119f,.04f,orange);
            Tube(.222f,.074f,.112f,hot);
            for (int i=0;i<4;i++) Tube(.184f+i*.022f,.101f,.014f,trim);
            Tube(.288f,.092f,.06f,shell);
            Tube(.32f,.102f,.035f,trim);
            lanceTip=Tube(.341f,.073f,.018f,hot);
            Part(body,PrimitiveType.Cube,new(0,.078f,.033f),new(.061f,.03f,.145f),trim);
            for (int i=0;i<4;i++)
                Part(body,PrimitiveType.Cube,new(0,.094f,-.015f+.03f*i),new(.041f,.005f,.013f),hot);
            body=burnerBody;
            Part(body,PrimitiveType.Capsule,new(0,-.074f,0),new(.092f,.116f,.092f),orange);
            Part(body,PrimitiveType.Cylinder,new(0,-.025f,0),new(.099f,.017f,.099f),trim);
            Tube(.027f,.073f,.105f,shell);
            Tube(-.026f,.055f,.012f,trim);
            Tube(-.034f,.028f,.008f,hot);
            Tube(.112f,.028f,.081f,trim);
            Tube(.155f,.051f,.042f,orange);
            Tube(.178f,.055f,.012f,trim);
            burnerTip=Tube(.188f,.036f,.009f,hot);
            Part(gun,PrimitiveType.Cube,new(0,-.106f,0),new(.072f,.135f,.066f),trim);
            if (local)
            {
                Part(gun,PrimitiveType.Sphere,new(0,-.111f,-.016f),new(.135f,.139f,.15f),trim);
                Part(gun,PrimitiveType.Capsule,new(.012f,-.15f,-.113f),new(.15f,.141f,.16f),orange).localRotation=Quaternion.Euler(69,0,0);
            }
            beam=gun.gameObject.AddComponent<LineRenderer>();
            light=new Material(Resources.Load<Shader>("ThermalBeam"));
            beam.sharedMaterial=light;
            beam.shadowCastingMode=ShadowCastingMode.Off;
            beam.positionCount=2;
            beam.useWorldSpace=true;
            tip=Part(gun,PrimitiveType.Sphere,Vector3.zero,Vector3.one*.081f,hot);
            Equip(false);
            Fire(false,default);
        }

        internal void Equip(bool lance)
        {
            var next=lance ? lanceTip : burnerTip;
            if (muzzle==next) return;
            muzzle=next;
            lanceBody.gameObject.SetActive(lance);
            burnerBody.gameObject.SetActive(!lance);
            beam.startWidth=lance ? .075f : .024f;
        }

        private static Transform Part(Transform parent,PrimitiveType kind,Vector3 p,Vector3 size,Material finish)
        {
            var obj=GameObject.CreatePrimitive(kind);
            var col=obj.GetComponent<Collider>();
            col.enabled=false;
            Object.Destroy(col);
            obj.transform.SetParent(parent,false);
            obj.transform.localPosition=p;
            obj.transform.localScale=size;
            var renderer=obj.GetComponent<MeshRenderer>();
            renderer.sharedMaterial=finish;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            return obj.transform;
        }

        private void Fire(bool on,Vector3 target)
        {
            beam.enabled=on;
            tip.gameObject.SetActive(on);
            if (!on) return;
            float pulse=.5f+.5f*Mathf.Sin(Time.time*39);
            beam.SetPosition(0,muzzle.position);
            beam.SetPosition(1,target);
            float scale=muzzle==lanceTip ? 1f : .38f;
            beam.endWidth=scale*(.16f+pulse*.025f);
            tip.position=target;
            tip.localScale=Vector3.one*(scale*(.09f+.035f*pulse));
        }

        internal void Hand(float stride,bool moving,bool trigger,Vector3 target)
        {
            float space=Vector3.Distance(root.position,target);
            root.localScale=Vector3.one*Mathf.Clamp(space*1.1f,.22f,1);
            bob=Mathf.Lerp(bob,moving ? .009f : 0,Time.deltaTime*12);
            gun.localPosition=new(.247f+bob*Mathf.Sin(stride),-.206f+bob*Mathf.Cos(stride*2),.385f);
            gun.localRotation=Quaternion.Euler(-10,-16,-8);
            Fire(trigger,target);
        }

        internal void Visible(bool value)
        {
            if (root.gameObject.activeSelf==value) return;
            root.gameObject.SetActive(value);
            placed=false;
        }

        internal void Place(Vector3 eye,SurfacePose pose,Vector3 target,bool local=false)
        {
            var forward=Vector3.ProjectOnPlane(pose.look,pose.up);
            var rotation=Quaternion.LookRotation(forward,pose.up);
            float blend=placed && !local ? 1-Mathf.Exp(-18*Time.deltaTime) : 1;
            var prev=root.localPosition;
            root.localPosition=Vector3.Lerp(prev,eye,blend);
            root.localRotation=Quaternion.Slerp(root.localRotation,rotation,blend);
            var delta=placed ? Vector3.ProjectOnPlane(root.localPosition-prev,pose.up) : Vector3.zero;
            float pitch=Vector3.SignedAngle(forward,pose.look,Vector3.Cross(pose.up,forward));
            crouch=Mathf.Lerp(crouch,pose.crouch,blend);
            suit.Pose(delta.magnitude/root.localScale.x,pitch,gun,crouch);
            placed=true;
            if (gun!=null) Fire(pose.firing && (local || Time.unscaledTime-pose.received<.24f),target);
        }

        public void Dispose()
        {
            if (root!=null) Object.Destroy(root.gameObject);
            Object.Destroy(shell); Object.Destroy(trim); Object.Destroy(orange);
            Object.Destroy(hot);
            Object.Destroy(light);
        }
    }
}
