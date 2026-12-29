using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    internal sealed partial class CrewSuit
    {
        private sealed partial class Chain
        {
            // Solve the elbow in a plane facing out from the ribs. Use the actual
            // sleeve and forearm lengths of the equipped silhouette.
            internal Vector3 Reach(Quaternion facing,Vector3 point,int side,float pitch)
            {
                BendArm(facing,point,facing*new Vector3(side,-.52f,-.78f),facing*Quaternion.Euler(-pitch,0,0));
                return Hand.position+Hand.rotation*new Vector3(0,-.103f,.018f);
            }

            internal void BendArm(Quaternion facing,Vector3 point,Vector3 hint,Quaternion wrist)
            {
                // Reset parents first, otherwise the previous elbow rotation
                // leaks into the forearm vector when the shoulder is reset.
                Shoulder.rotation=facing;
                Elbow.rotation=facing;
                Hand.rotation=facing;
                Vector3 upper=Elbow.position-Shoulder.position;
                Vector3 lower=Hand.position-Elbow.position;
                Vector3 goal=point-Shoulder.position;
                float a=upper.magnitude,b=lower.magnitude;
                float d=Mathf.Clamp(goal.magnitude,Mathf.Abs(a-b)+.002f,a+b-.002f);
                Vector3 aim=goal.normalized;
                Vector3 pole=Vector3.ProjectOnPlane(hint,aim).normalized;
                float along=(d*d+a*a-b*b)/(2*d);
                Vector3 elbow=aim*along+pole*Mathf.Sqrt(Mathf.Max(0,a*a-along*along));
                Shoulder.rotation=Quaternion.FromToRotation(upper,elbow)*facing;
                Elbow.rotation=Quaternion.FromToRotation(lower,aim*d-elbow)*facing;
                Hand.rotation=wrist;
            }

            internal void Fold(Quaternion facing,float bend,bool stool)
            {
                // Keep boots in front of the upholstery as the pelvis moves back.
                float thighAngle=88*bend;
                float shinAngle=11*Mathf.Sin(bend*Mathf.PI)+9*bend;
                thigh.rotation=facing*Quaternion.Euler(-thighAngle,0,0);
                calf.rotation=facing*Quaternion.Euler(-shinAngle,0,0);
                ankle.rotation=facing*Quaternion.Euler((stool?9:15)*bend*bend,0,0);
            }
        }

        internal Vector3 AtFurniture(float sit,bool stool,bool hockey,float stridePhase,float strideWeight,
            Vector3 target,float reach,float time)
        {
            var facing=body.rotation;
            finish.SetVector("_SuitUp",body.up);
            var breath=DeckMotion.Breathe(time);
            var step=DeckMotion.Step(stridePhase);
            var lowering=DeckMotion.Lower(Mathf.Min(1,sit*1.35f));
            float bend=Mathf.Clamp01(lowering.x);
            float lean=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.6f,1,sit));
            float action=hockey?Mathf.Clamp01((target-body.parent.position).magnitude-.58f):reach;
            float drop=hockey ? .048f+.024f*action+.36f*strideWeight*step.x : (stool?.291f:.266f)*bend*bend;
            body.localPosition=Vector3.down*(PlanetIce.EyeHeight+drop/body.parent.lossyScale.y);
            float torso=hockey?17+13*action:lowering.y*(stool?.32f:.62f)*lean+(stool?9:5)*bend+18*reach;
            float roll=hockey ? step.y*strideWeight : lowering.z*.22f*lean;
            float turn=reach>0 ? Mathf.Clamp((Quaternion.Inverse(facing)*(target-body.position)).x*44,-24,24)*reach : 0;
            chest.rotation=facing*Quaternion.Euler(torso+breath.x,turn-10*reach,roll+breath.z*.61f);
            head.rotation=facing*Quaternion.Euler((hockey?28:stool?24:3)+breath.x+6*reach,turn+breath.y,breath.z*.4f);
            var left=current.Left;
            var right=current.Right;
            if (hockey)
            {
                float travel=step.z*strideWeight;
                left.Step(facing,drop/body.lossyScale.y,-.43f,Mathf.Max(0,travel*4));
                right.Step(facing,drop/body.lossyScale.y,.21f,Mathf.Max(0,-travel*4));
            }
            else
            {
                left.Fold(facing,bend,stool);
                right.Fold(facing,bend,stool);
            }
            // Hands rest over the thighs until a move is confirmed by the host.
            Vector3 origin=body.position+Vector3.up*drop;
            Vector3 World(float x,float y,float z) => origin+facing*new Vector3(x,y,z);
            float handHeight=Mathf.Lerp(.924f,stool?.81f:.826f,bend);
            float forward=Mathf.Lerp(.055f,stool?.112f:.187f,bend);
            float spread=Mathf.Lerp(.265f,.136f,bend);
            left.Reach(facing,hockey?World(-.29f,1.164f+.035f*action,.123f):World(-spread,handHeight,forward),-1,hockey?48:65*bend);
            Vector3 rest=World(spread,handHeight,forward);
            Vector3 contact=target+Vector3.up*(hockey?.182f:.207f)-facing*Vector3.forward*.098f;
            // Clear the front edge before extending towards a square.
            float extend=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.39f,1,reach));
            Vector3 aim=Vector3.Lerp(rest,contact,extend)+Vector3.up*(.21f*Mathf.Sin(reach*Mathf.PI));
            return right.Reach(facing,aim,1,Mathf.Lerp(65*bend,68,reach));
        }
    }
}
