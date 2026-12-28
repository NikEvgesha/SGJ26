using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Object=UnityEngine.Object;

namespace LittlePlanet.PlanetSystem
{
    internal sealed partial class IceVolume
    {
        internal const int BallRecord=int.MinValue+2;
        internal const int BallLimit=64, RollPhases=3;
        internal const float MaxBallRadius=.56f;
        private const float MinSweepRadius=.30f, SeedFraction=.45f, RollingFraction=.10f;
        internal enum BallMode : byte { Free, Roll, Carry }

        internal sealed class Snowball
        {
            internal Vector3 foot;
            internal float radius;
            internal BallMode mode;
            internal ulong owner;
            internal bool settle,resting;
            internal SnowTrail trail;
            internal Transform view;
            internal int below=-1;
            internal byte faceAngle=NoFace;
            internal GameObject face;
            internal Vector3 Center => foot+foot.normalized*radius;
        }

        private readonly List<Snowball> balls=new();
        internal bool BallLimitReached => balls.Count>=BallLimit;
        private Mesh ballMesh;
        private Material ballPaint;
        private static bool IsBall(int id) => id>=BallRecord && id<BallRecord+BallLimit;

        internal Snowball ControlledBall(ulong player)
        {
            foreach (var b in balls) if (b.mode!=BallMode.Free && b.owner==player) return b;
            return null;
        }

        private static Vector3 Ahead(SurfacePose pose,float radius)
        {
            var forward=Vector3.ProjectOnPlane(pose.look,pose.up).normalized;
            return (pose.up*pose.height+forward*(.73f+Mathf.Max(.15f,radius))).normalized;
        }

        private static void Pack(Snowball b,float snow)
        {
            // Hand-packing the seed retains more powder than rolling over it.
            float r=b.radius;
            float fraction=r==0 ? SeedFraction : RollingFraction;
            b.radius=Mathf.Min(MaxBallRadius,Mathf.Pow(r*r*r+snow*(3*fraction/(4*Mathf.PI)),1f/3));
        }

        internal bool HandleBall(ulong player,SurfacePose pose,bool lift,HashSet<int> updates,int? expectedTop=null)
        {
            var b=ControlledBall(player);
            int top=lift && b?.mode!=BallMode.Roll ? AimedTop(pose) : -1;
            // A delayed action must not take or stack on a different ball.
            if (expectedTop.HasValue && expectedTop.Value!=top) return false;
            if (b!=null)
            {
                if (lift && b.mode==BallMode.Roll) b.mode=BallMode.Carry;
                else if (top>=0)
                {
                    if (!StackBall(b,top,pose)) return false;
                }
                else
                {
                    if (b.mode==BallMode.Carry)
                    {
                        var point=planet.Ice.SnowFloor(Ahead(pose,b.radius),pose.height);
                        if (OverlapsBall(b,point+point.normalized*b.radius)) return false;
                        b.foot=point;
                    }
                    ReleaseBall(b);
                }
                updates.Add(BallRecord+balls.IndexOf(b));
                return true;
            }

            var ahead=Ahead(pose,.15f)*pose.height;
            float best=1.15f*1.15f;
            if (top>=0) b=balls[top];
            for (int i=0;top<0 && i<balls.Count;i++)
            {
                var candidate=balls[i];
                if (candidate.mode!=BallMode.Free || candidate.below>=0) continue;
                float distance=(candidate.foot-ahead).sqrMagnitude;
                if (distance>=best || (candidate.Center-pose.Eye).sqrMagnitude>4.84f || Above(i)>=0) continue;
                var tr=planet.transform;
                if (Physics.Linecast(tr.TransformPoint(pose.Eye),tr.TransformPoint(candidate.Center),
                    Mask,QueryTriggerInteraction.Ignore)) continue;
                b=candidate;
                best=distance;
            }
            if (b==null)
            {
                if (lift || BallLimitReached) return false;
                var point=planet.Ice.SnowFloor(ahead.normalized,pose.height);
                if (Mathf.Abs(point.magnitude-pose.height)>.52f) return false;
                foreach (var other in balls)
                    if ((other.foot-point).sqrMagnitude<.36f) return false;
                var trail=new SnowTrail();
                float snow=SweepSnow(trail,point,point,MinSweepRadius);
                if (snow<=0) return false;
                b=new Snowball { foot=point,trail=trail,settle=true };
                Pack(b,snow);
                balls.Add(b);
            }
            b.below=-1;
            b.faceAngle=NoFace;
            b.resting=false;
            b.owner=player;
            b.mode=lift ? BallMode.Carry : BallMode.Roll;
            updates.Add(BallRecord+balls.IndexOf(b));
            return true;
        }

        private static void ReleaseBall(Snowball b)
        {
            b.resting=false;
            b.mode=BallMode.Free;
            b.owner=0;
            b.settle=true;
        }

        internal void ReleaseBalls(ulong? player,HashSet<int> updates)
        {
            for (int i=0;i<balls.Count;i++)
            {
                var b=balls[i];
                if (b.mode==BallMode.Free || player.HasValue && b.owner!=player.Value) continue;
                ReleaseBall(b);
                updates?.Add(BallRecord+i);
            }
        }

        internal void AdvanceBalls(ulong localId,SurfacePose local,Dictionary<ulong,SurfacePose> others,
            HashSet<int> updates,int phase=0)
        {
            // Distribute the expensive mesh/collider changes across three heat
            // ticks. Rank only active balls so old dropped ones cannot skew it.
            int active=0;
            for (int i=0;i<balls.Count;i++)
            {
                var b=balls[i];
                if (b.mode==BallMode.Free || active++%RollPhases!=phase) continue;
                var pose=local;
                if (b.owner!=localId && (!others.TryGetValue(b.owner,out pose) ||
                    Time.unscaledTime-pose.received>.35f)) continue;
                var up=Ahead(pose,b.radius);
                if ((up*b.foot.magnitude-b.foot).sqrMagnitude<.0036f) continue;
                var point=planet.Ice.SnowFloor(up,pose.height);
                // Carried visuals use the replicated suit pose. Keep just a
                // landing point on the host for saves, drop and disconnect.
                if (b.mode==BallMode.Carry) { b.foot=point; continue; }
                float distance=(point-b.foot).sqrMagnitude;
                if (distance>2.25f || Mathf.Abs(point.magnitude-pose.height)>.72f)
                {
                    ReleaseBall(b);
                }
                else
                {
                    if (b.radius<MaxBallRadius)
                    {
                        float snow=SweepSnow(b.trail??=new SnowTrail(),b.foot,point,Mathf.Max(MinSweepRadius,b.radius));
                        if (snow>0) { Pack(b,snow); b.settle=true; }
                    }
                    b.foot=point;
                }
                updates.Add(BallRecord+i);
            }
        }

        // A torch can remove the ground beneath a resting ball. Only retest
        // support for nearby edits, once the new colliders have been published.
        private void InvalidateBallSupport(int block)
        {
            foreach (var b in balls)
                if (b.below<0 && b.mode!=BallMode.Carry && blocks[block].bounds.SqrDistance(b.foot)<.04f) b.settle=true;
        }

        internal void SettleBalls(HashSet<int> updates)
        {
            for (int i=0;i<balls.Count;i++)
            {
                var b=balls[i];
                if (!b.settle || b.below>=0 || b.mode==BallMode.Carry) continue;
                b.settle=false;
                var point=planet.Ice.SnowFloor(b.foot.normalized,b.foot.magnitude);
                if ((point-b.foot).sqrMagnitude<.000001f) continue;
                b.resting=false;
                b.foot=point;
                updates.Add(BallRecord+i);
                MoveStack(i,updates);
            }
        }

        private static void WriteBall(BinaryWriter w,Snowball b,bool network)
        {
            w.Write(b.foot.x); w.Write(b.foot.y); w.Write(b.foot.z);
            w.Write(b.radius);
            // Preserve legacy mode bytes 0..2. Only stacked records need
            // an extra byte, for the head direction (255 means no face).
            if (b.below>=0)
            {
                w.Write((byte)(3+b.below));
                w.Write(b.faceAngle);
                return;
            }
            w.Write((byte)(network ? b.mode : BallMode.Free));
            if (network && b.mode!=BallMode.Free) w.Write(b.owner);
        }

        private void ReadBall(BinaryReader r,int index,bool restoring)
        {
            Vector3 foot=new(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
            float radius=r.ReadSingle();
            byte mode=r.ReadByte();
            int below=mode>=3 ? mode-3 : -1;
            if (below>=BallLimit || below==index) throw new InvalidDataException();
            byte angle=below>=0 ? r.ReadByte() : NoFace;
            if (below>=0) mode=0;
            if (index>balls.Count || !(radius>0 && radius<=MaxBallRadius) ||
                !(foot.sqrMagnitude>1 && foot.sqrMagnitude<1000000) || mode>(byte)BallMode.Carry)
                throw new InvalidDataException();
            ulong owner=mode==0 ? 0 : r.ReadUInt64();
            if (index==balls.Count) balls.Add(new Snowball());
            var b=balls[index];
            b.resting=false;
            b.foot=foot;
            b.radius=radius;
            b.mode=restoring ? BallMode.Free : (BallMode)mode;
            b.owner=restoring ? 0 : owner;
            b.below=below;
            b.faceAngle=angle;
            b.settle=restoring && below<0;
        }

        internal void DrawBalls(ulong localId,SurfacePose local,Dictionary<ulong,SurfacePose> others)
        {
            foreach (var b in balls)
            {
                if (b.resting && b.mode==BallMode.Free) continue;
                Vector3 target=b.Center;
                var pose=local;
                if (b.mode==BallMode.Carry && (b.owner==localId || others.TryGetValue(b.owner,out pose)))
                {
                    var forward=Vector3.ProjectOnPlane(pose.look,pose.up).normalized;
                    var right=Vector3.Cross(pose.up,forward);
                    // Leave the central line of sight unobstructed when carrying.
                    float side=.23f+b.radius*.88f;
                    target=pose.Eye+forward*(.44f+b.radius*.72f)+right*side-pose.up*.32f;
                }
                if (!b.view)
                {
                    if (!ballMesh) MakeBallMesh();
                    var obj=new GameObject("Снежный шар");
                    obj.AddComponent<MeshFilter>().sharedMesh=ballMesh;
                    obj.AddComponent<MeshRenderer>().sharedMaterial=ballPaint;
                    b.view=obj.transform;
                    b.view.SetParent(root.transform,false);
                    b.view.localPosition=target;
                    b.view.localScale=Vector3.one*b.radius;
                }
                if (b.faceAngle!=NoFace || b.face) ShowFace(b);
                var old=b.view.localPosition;
                if (old==target && b.view.localScale.x==b.radius)
                {
                    b.resting=b.mode==BallMode.Free;
                    continue;
                }
                b.resting=false;
                float blend=(target-old).sqrMagnitude>4 ? 1 : 1-Mathf.Exp(-22*Time.deltaTime);
                var next=Vector3.Lerp(old,target,blend);
                if ((next-target).sqrMagnitude<.000001f) next=target;
                if (b.mode==BallMode.Roll)
                {
                    var spin=Vector3.Cross(b.foot.normalized,next-old);
                    b.view.localRotation=Quaternion.AngleAxis(spin.magnitude*Mathf.Rad2Deg/b.radius,spin)*b.view.localRotation;
                }
                b.view.localPosition=next;
                b.view.localScale=Vector3.one*b.radius;
            }
        }

        // One flat-shaded mesh and material shared by the whole crew. Slight
        // variation between facets makes rotation visible against white snow.
        private void MakeBallMesh()
        {
            const int sides=14,rings=9;
            var points=new List<Vector3>();
            var colors=new List<Color32>();
            var indices=new List<int>();
            Vector3 At(int x,int y)
            {
                float lat=Mathf.PI*(y/(float)rings-.5f);
                float lon=2*Mathf.PI*((x%sides)+.5f*(y%2))/sides;
                return new Vector3(Mathf.Cos(lon)*Mathf.Cos(lat),Mathf.Sin(lat),Mathf.Sin(lon)*Mathf.Cos(lat));
            }
            void Face(Vector3 a,Vector3 b,Vector3 c)
            {
                var tint=Color.Lerp(new Color(.65f,.81f,.94f,0),new Color(.97f,1,1,0),
                    Mathf.Repeat(points.Count*.618034f,1));
                for (int j=0;j<3;j++) { indices.Add(indices.Count); colors.Add(tint); }
                points.Add(a); points.Add(b); points.Add(c);
            }
            for (int x=0;x<sides;x++)
                for (int y=0;y<rings;y++)
                {
                    var a=At(x,y); var b=At(x,y+1); var c=At(x+1,y+1); var d=At(x+1,y);
                    if (y<rings-1) Face(a,b,c);
                    if (y>0) Face(a,c,d);
                }
            ballMesh=new Mesh { name="Packed snow" };
            ballMesh.SetVertices(points);
            ballMesh.SetColors(colors);
            ballMesh.SetTriangles(indices,0);
            ballMesh.RecalculateNormals();
            var normals=ballMesh.normals;
            for (int i=0;i<normals.Length;i++) normals[i]=Vector3.Slerp(normals[i],points[i],.42f);
            ballMesh.normals=normals;
            ballPaint=new Material(Resources.Load<Shader>("SurfaceKit"));
            ballPaint.EnableKeyword("KIT_PAINTED");
        }

        private void DisposeBalls()
        {
            if (snowFace) Object.Destroy(snowFace);
            if (ballMesh) Object.Destroy(ballMesh);
            if (ballPaint) Object.Destroy(ballPaint);
        }
    }
}
