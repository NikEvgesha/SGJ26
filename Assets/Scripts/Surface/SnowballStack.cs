using System.Collections.Generic;
using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    internal sealed partial class IceVolume
    {
        private const byte NoFace=byte.MaxValue;
        private const float StackReach=2.5f;
        private Mesh snowFace;

        // Only the upper ball stores a link. Indices never change, and the
        // lower ball may arrive in a later batch of a join/save snapshot.
        private int Above(int index)
        {
            for (int i=0;i<balls.Count;i++)
                if (balls[i].below==index) return i;
            return -1;
        }

        internal int AimedTop(SurfacePose pose)
        {
            var eye=pose.Eye;
            int hit=-1;
            float best=StackReach;
            for (int i=0;i<balls.Count;i++)
            {
                var b=balls[i];
                if (b.mode!=BallMode.Free || (b.foot-eye).sqrMagnitude>10) continue;
                var delta=b.Center-eye;
                float along=Vector3.Dot(delta,pose.look);
                if (along<=0 || along>=best) continue;
                float reach=b.radius+.09f;
                if ((delta-along*pose.look).sqrMagnitude>reach*reach) continue;
                best=along;
                hit=i;
            }
            if (hit<0) return -1;
            var tr=planet.transform;
            if (Physics.Linecast(tr.TransformPoint(eye),tr.TransformPoint(balls[hit].Center),
                Mask,QueryTriggerInteraction.Ignore)) return -1;
            for (int level=0;level<2;level++)
            {
                int next=Above(hit);
                if (next<0) break;
                hit=next;
            }
            return (balls[hit].Center-eye).sqrMagnitude<=StackReach*StackReach ? hit : -1;
        }

        internal string StackHint(SurfacePose pose,bool carrying)
        {
            int target=AimedTop(pose);
            if (target<0) return carrying ? "V  положить   ·   Наведите на шар, чтобы поставить сверху" : null;
            var b=balls[target];
            if (!carrying) return b.below<0 ? "V   ·   Поднять шар" : "V   ·   Снять верхний шар";
            if (b.faceAngle!=NoFace) return "Снеговик готов   ·   Выберите другое место";
            return b.below<0 ? "V   ·   Поставить сверху" : "V   ·   Поставить голову";
        }

        private static Vector3 OnTop(Snowball support,Snowball ball)
        {
            // Sink the surfaces slightly into one another to join the facets.
            float overlap=.24f*Mathf.Min(support.radius,ball.radius);
            return support.foot+support.foot.normalized*(2*support.radius-overlap);
        }

        private bool OverlapsBall(Snowball carried,Vector3 center,int support=-1)
        {
            for (int i=0;i<balls.Count;i++)
            {
                var other=balls[i];
                if (other==carried || i==support || other.mode==BallMode.Carry) continue;
                float distance=other.radius+carried.radius;
                if ((center-other.Center).sqrMagnitude<distance*distance) return true;
            }
            return false;
        }

        private bool StackBall(Snowball carried,int target,SurfacePose pose)
        {
            var support=balls[target];
            if (support.faceAngle!=NoFace || support.mode!=BallMode.Free || Above(target)>=0) return false;
            var foot=OnTop(support,carried);
            var up=foot.normalized;
            var center=foot+up*carried.radius;
            var tr=planet.transform;
            if (OverlapsBall(carried,center,target) ||
                Physics.CheckSphere(tr.TransformPoint(center),carried.radius*.96f,Mask,QueryTriggerInteraction.Ignore))
                return false;
            ReleaseBall(carried);
            carried.foot=foot;
            carried.below=target;
            carried.settle=false;
            if (support.below>=0)
            {
                var toward=Vector3.ProjectOnPlane(pose.Eye-center,up);
                float yaw=Vector3.SignedAngle(ReferenceForward(up),toward,up);
                carried.faceAngle=(byte)(Mathf.RoundToInt(Mathf.Repeat(yaw,360)*255/360)%255);
            }
            return true;
        }

        private void MoveStack(int bottom,HashSet<int> updates)
        {
            for (int level=0;level<2;level++)
            {
                int next=Above(bottom);
                if (next<0) break;
                var b=balls[next];
                b.foot=OnTop(balls[bottom],b);
                b.resting=false;
                updates.Add(BallRecord+next);
                bottom=next;
            }
        }

        private static Vector3 ReferenceForward(Vector3 up) =>
            Vector3.Cross(up,Mathf.Abs(up.y)<.98f ? Vector3.up : Vector3.right).normalized;

        private void ShowFace(Snowball b)
        {
            if (b.faceAngle==NoFace)
            {
                if (b.face && b.face.activeSelf) b.face.SetActive(false);
                return;
            }
            if (!b.face)
            {
                if (!snowFace) snowFace=BuildFace();
                b.face=new GameObject("Улыбка снеговика");
                b.face.transform.SetParent(b.view,false);
                b.face.AddComponent<MeshFilter>().sharedMesh=snowFace;
                b.face.AddComponent<MeshRenderer>().sharedMaterial=ballPaint;
            }
            if (!b.face.activeSelf) b.face.SetActive(true);
            var up=b.foot.normalized;
            var forward=Quaternion.AngleAxis(b.faceAngle*(360f/255),up)*ReferenceForward(up);
            b.view.localRotation=Quaternion.LookRotation(forward,up);
        }

        // All coals and the carrot share one tiny vertex-painted mesh per world.
        private static Mesh BuildFace()
        {
            var vertices=new List<Vector3>();
            var colors=new List<Color32>();
            var indices=new List<int>();
            Color32 coal=new(7,12,22,0),orange=new(255,87,9,0);
            void Triangle(Vector3 a,Vector3 b,Vector3 c,Color32 tint)
            {
                vertices.Add(a); vertices.Add(b); vertices.Add(c);
                for (int i=0;i<3;i++) { colors.Add(tint); indices.Add(indices.Count); }
            }
            void Detail(float x,float y,float size,float height,Color32 tint)
            {
                var normal=new Vector3(x,y,Mathf.Sqrt(1-x*x-y*y));
                var side=Vector3.Cross(Vector3.up,normal).normalized;
                var up=Vector3.Cross(normal,side);
                var center=normal*.98f;
                const int sides=8;
                Vector3 Rim(int i)
                {
                    float a=2*Mathf.PI*i/sides;
                    return center+(side*Mathf.Cos(a)+up*Mathf.Sin(a))*size;
                }
                for (int i=0;i<sides;i++)
                {
                    var a=Rim(i); var b=Rim(i+1);
                    Triangle(a,b,normal*(1+height),tint);
                    Triangle(b,a,normal*.84f,tint);
                }
            }
            Detail(-.34f,.23f,.128f,.075f,coal);
            Detail(.34f,.23f,.128f,.075f,coal);
            Detail(0,-.045f,.155f,.65f,orange);
            for (int i=-2;i<=2;i++) Detail(i*.195f,-.46f+.04f*i*i,.073f,.05f,coal);
            var mesh=new Mesh { name="Coal and carrot" };
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(indices,0);
            mesh.RecalculateNormals();
            return mesh;
        }
    }
}
