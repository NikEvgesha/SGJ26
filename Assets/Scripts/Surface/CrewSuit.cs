using System.Collections.Generic;
using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    // The two silhouettes share the rig root, neck and torso. Their joints sit at
    // different shoulder, elbow and ankle positions in the FBX rest pose.
    internal sealed partial class CrewSuit
    {
        private readonly Transform body,chest,head;
        private readonly Material finish;
        private readonly Color[] palette=new Color[SuitStyle.ZoneCount];
        private readonly Dictionary<string,SkinnedMeshRenderer> kit=new();
        private readonly Limbs female,male;
        private Limbs current;
        private SuitStyle? wearing;
        private float phase,stride;

        private sealed class Limbs
        {
            internal readonly Chain Left,Right;
            internal Limbs(Dictionary<string,Transform> bones,string prefix)
            {
                Left=new Chain(bones,prefix+"L");
                Right=new Chain(bones,prefix+"R");
            }
        }

        private sealed partial class Chain
        {
            internal readonly Transform Shoulder,Elbow,Hand;
            private readonly Transform thigh,calf,ankle;
            private readonly float first,second,restThigh,restCalf,height,forward;

            internal Chain(Dictionary<string,Transform> bones,string prefix)
            {
                Shoulder=bones[prefix+"Sleeve"];
                Elbow=bones[prefix+"Elbow"];
                Hand=bones[prefix+"Hand"];
                thigh=bones[prefix+"Thigh"];
                calf=bones[prefix+"Calf"];
                ankle=bones[prefix+"Ankle"];
                // The FBX joints have identity rotations in model space.
                Vector3 a=calf.localPosition,b=ankle.localPosition;
                height=-a.y-b.y;
                forward=a.z+b.z;
                first=Mathf.Sqrt(a.y*a.y+a.z*a.z);
                second=Mathf.Sqrt(b.y*b.y+b.z*b.z);
                restThigh=Mathf.Atan2(a.z,-a.y);
                restCalf=Mathf.Atan2(b.z,-b.y);
            }

            internal void Step(Quaternion facing,float drop,float reach,float lift)
            {
                // Solve in the leg's sagittal plane. Account for the actual rest bend
                // and the uneven lengths on either side of the kneecap.
                // Offset the ankle by the part of the sole touching the ground.
                float roll=11*lift-6*reach;
                float angle=roll*Mathf.Deg2Rad;
                float tip=(angle<0?-.078f:.184f)*Mathf.Sin(angle)-.226f*(1-Mathf.Cos(angle));
                float y=height-drop-lift*.087f-tip;
                float z=forward+reach*.222f;
                float d=Mathf.Clamp(Mathf.Sqrt(y*y+z*z),.04f,first+second);
                float direction=Mathf.Atan2(z,y);
                float bend=Mathf.Acos(Mathf.Clamp((d*d-first*first-second*second)/(2*first*second),-1,1));
                float hip=direction+Mathf.Atan2(second*Mathf.Sin(bend),first+second*Mathf.Cos(bend));
                thigh.rotation=facing*Quaternion.Euler((restThigh-hip)*Mathf.Rad2Deg,0,0);
                calf.rotation=facing*Quaternion.Euler((restCalf-hip+bend)*Mathf.Rad2Deg,0,0);
                ankle.rotation=facing*Quaternion.Euler(roll,0,0);
            }
        }

        internal CrewSuit(Transform eyes)
        {
            body=Object.Instantiate(Resources.Load<GameObject>("SuitKit"),eyes,false).transform;
            body.localPosition=Vector3.down*PlanetIce.EyeHeight;
            // The source model is 1.80 m, with the visor centre 1.6056 m above the soles.
            body.localScale=Vector3.one*(PlanetIce.EyeHeight/1.6056f);
            if (body.TryGetComponent<Animator>(out var animator)) animator.enabled=false;
            var bones=new Dictionary<string,Transform>();
            foreach (var joint in body.GetComponentsInChildren<Transform>(true)) bones[joint.name]=joint;
            chest=bones["Chest"];
            head=bones["Head"];
            female=new Limbs(bones,"F");
            male=new Limbs(bones,"M");
            finish=new Material(Resources.Load<Shader>("SuitKitPaint"));
            foreach (var item in body.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                kit.Add(item.name,item);
                item.sharedMaterial=finish;
                item.rootBone=body;
                item.localBounds=new Bounds(new Vector3(0,.97f,.03f),new Vector3(1.36f,2.32f,1.74f));
                item.enabled=false;
            }
        }

        internal void Dispose() => Object.Destroy(finish);

        // The thumbnail camera isolates just one module on the very same rig.
        internal void Apply(SuitStyle style,int isolate=-1)
        {
            if (isolate<0 && wearing.HasValue && style.Same(wearing.Value)) return;
            bool changeMesh=isolate>=0 || !wearing.HasValue || style.Male!=wearing.Value.Male;
            for (int i=0;!changeMesh && i<4;i++) changeMesh=style.Item(i)!=wearing.Value.Item(i);
            wearing=isolate<0 ? style : null;
            style.Fill(palette);
            finish.SetColorArray("_Cloth",palette);
            if (!changeMesh) return;
            current=style.Male?male:female;
            string form=style.Male?"M":"F";
            foreach (var part in kit.Values) part.enabled=false;
            if (isolate<0 || isolate==0) kit["Helm"+style.Item(0)].enabled=true;
            if (isolate<0 || isolate==1)
            {
                kit["Form"+form].enabled=true;
                kit["Trim"+form+(style.Item(1)-SuitStyle.First(1))].enabled=true;
            }
            if (isolate<0 || isolate==2) kit["Boot"+form+(style.Item(2)-SuitStyle.First(2))].enabled=true;
            if ((isolate<0 || isolate==3) && style.Item(3)!=21)
                kit["Pack"+(style.Item(3)-SuitStyle.First(3))].enabled=true;
        }

        internal void Pose(float distance,float pitch,Transform burner,float crouch)
        {
            var facing=body.rotation;
            finish.SetVector("_SuitUp",body.up);
            float speed=distance/Mathf.Max(.001f,Time.deltaTime);
            stride=Mathf.MoveTowards(stride,Mathf.Clamp01(speed/1.6f),Time.deltaTime*9);
            phase=Mathf.Repeat(phase+Mathf.Min(distance*6.4f,Time.deltaTime*15.8f),2*Mathf.PI);
            float swing=stride*Mathf.Sin(phase)*(1-.62f*crouch);
            float lift=stride*Mathf.Cos(phase)*(1-.7f*crouch);
            // Let the pelvis dip between footfalls without moving the camera or collider.
            float dip=.027f*swing*swing;
            body.localPosition=Vector3.down*(PlanetIce.EyeHeight+dip*body.localScale.y);
            float drop=PlanetIce.CrouchDrop*crouch/body.localScale.y+dip;
            var left=current.Left;
            var right=current.Right;
            left.Step(facing,drop,swing,Mathf.Max(0,lift));
            right.Step(facing,drop,-swing,Mathf.Max(0,-lift));
            chest.rotation=facing*Quaternion.Euler(10*crouch+4*stride,-5*swing,0);
            head.rotation=facing*Quaternion.Euler(Mathf.Clamp(pitch*.45f,-18,23),0,0);
            left.Shoulder.rotation=facing*Quaternion.Euler(20*swing-8*crouch,0,0);
            left.Elbow.rotation=facing*Quaternion.Euler(20*swing-17*stride-23*crouch,0,0);
            left.Hand.localRotation=Quaternion.identity;
            if (burner==null)
            {
                right.Shoulder.rotation=facing*Quaternion.Euler(-20*swing-8*crouch,0,0);
                right.Elbow.rotation=facing*Quaternion.Euler(-20*swing-17*stride-23*crouch,0,0);
                right.Hand.localRotation=Quaternion.identity;
                return;
            }
            right.Shoulder.rotation=facing*Quaternion.Euler(-40+pitch*.3f,0,-12);
            right.Elbow.rotation=facing*Quaternion.Euler(-83+pitch*.57f,0,-16);
            right.Hand.rotation=facing*Quaternion.Euler(-49+pitch*.68f,0,-9);
            burner.localRotation=Quaternion.Euler(pitch,0,0);
            var wrist=burner.parent.InverseTransformPoint(right.Hand.position);
            burner.localPosition=wrist+burner.localRotation*new Vector3(0,.079f,.041f);
        }
    }
}
