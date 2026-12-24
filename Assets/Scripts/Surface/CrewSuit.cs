using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    // The network pose is anchored at the eyes. The Humanoid prefab stands on its origin.
    internal sealed class CrewSuit
    {
        private readonly Transform body;
        private readonly float legLength, restBend;
        private readonly Joint head, leftArm, leftForearm, rightArm, rightForearm, rightHand;
        private readonly Joint leftThigh, leftShin, leftFoot, rightThigh, rightShin, rightFoot;
        private float phase, stride;

        // Keep the imported bone axes and apply each rotation relative to the T-pose.
        private readonly struct Joint
        {
            public readonly Transform Bone;
            private readonly Quaternion rest;

            public Joint(Animator animator, HumanBodyBones id)
            {
                Bone=animator.GetBoneTransform(id);
                rest=Quaternion.Inverse(animator.transform.rotation)*Bone.rotation;
            }

            public void Rotate(Quaternion facing, float pitch, float roll=0)
            {
                Bone.rotation=facing*Quaternion.Euler(pitch,0,roll)*rest;
            }
        }

        internal CrewSuit(Transform eyes)
        {
            body=Object.Instantiate(Resources.Load<GameObject>("Astronaut"),eyes,false).transform;
            body.localPosition=Vector3.down*PlanetIce.EyeHeight;
            var animator=body.GetComponent<Animator>();
            head=new(animator,HumanBodyBones.Head);
            leftArm=new(animator,HumanBodyBones.LeftUpperArm);
            leftForearm=new(animator,HumanBodyBones.LeftLowerArm);
            rightArm=new(animator,HumanBodyBones.RightUpperArm);
            rightForearm=new(animator,HumanBodyBones.RightLowerArm);
            rightHand=new(animator,HumanBodyBones.RightHand);
            leftThigh=new(animator,HumanBodyBones.LeftUpperLeg);
            leftShin=new(animator,HumanBodyBones.LeftLowerLeg);
            leftFoot=new(animator,HumanBodyBones.LeftFoot);
            rightThigh=new(animator,HumanBodyBones.RightUpperLeg);
            rightShin=new(animator,HumanBodyBones.RightLowerLeg);
            rightFoot=new(animator,HumanBodyBones.RightFoot);
            var hip=eyes.InverseTransformPoint(leftThigh.Bone.position);
            var knee=eyes.InverseTransformPoint(leftShin.Bone.position);
            var ankle=eyes.InverseTransformPoint(leftFoot.Bone.position);
            // The imported knee already bends forward slightly in the T-pose.
            legLength=hip.y-ankle.y;
            restBend=Mathf.Atan2(2*knee.z-hip.z-ankle.z,legLength);
            animator.enabled=false;
        }

        internal void Pose(float distance, float pitch, Transform burner, float crouch)
        {
            var facing=body.rotation;
            float speed=distance/Mathf.Max(.001f,Time.deltaTime);
            stride=Mathf.MoveTowards(stride,Mathf.Clamp01(speed/1.6f),Time.deltaTime*9);
            phase=Mathf.Repeat(phase+distance*7,2*Mathf.PI);
            // Bend each leg to absorb the camera drop while keeping the boots on the floor.
            float heightRatio=1-PlanetIce.CrouchDrop*crouch/legLength;
            float squat=(Mathf.Acos(heightRatio*Mathf.Cos(restBend))-restBend)*Mathf.Rad2Deg;
            float swing=stride*Mathf.Sin(phase)*(1-.62f*crouch);
            float lift=stride*Mathf.Cos(phase)*(1-.7f*crouch);
            void Step(Joint thigh,Joint shin,Joint foot,float reach,float bend)
            {
                bend=Mathf.Max(0,bend);
                thigh.Rotate(facing,-squat-24*reach-14*bend);
                shin.Rotate(facing,squat-24*reach+25*bend);
                foot.Rotate(facing,10*bend);
            }
            Step(leftThigh,leftShin,leftFoot,swing,lift);
            Step(rightThigh,rightShin,rightFoot,-swing,-lift);
            head.Rotate(facing,Mathf.Clamp(pitch*.45f,-18,22));
            leftArm.Rotate(facing,20*swing,75);
            leftForearm.Rotate(facing,20*swing-16,81);
            if (burner==null)
            {
                rightArm.Rotate(facing,-20*swing,-75);
                rightForearm.Rotate(facing,-20*swing-16,-81);
                return;
            }

            rightArm.Rotate(facing,-34+pitch*.22f,-73);
            rightForearm.Rotate(facing,-88+pitch*.52f,-84);
            rightHand.Rotate(facing,-90+pitch*.65f,-84);
            // Centre the grip on the palm while aiming independently of the elbow.
            burner.localRotation=Quaternion.Euler(pitch,0,0);
            var wrist=burner.parent.InverseTransformPoint(rightHand.Bone.position);
            burner.localPosition=wrist+burner.localRotation*new Vector3(0,.106f,.045f);
        }
    }
}
