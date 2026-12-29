using System;
using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;

namespace LittlePlanet.PlanetSystem
{
    // Pieces are world geometry. All observers see the same table as the participants.
    internal sealed partial class ClubView : IDisposable
    {
        internal static readonly Vector3 Target=new(-3,2.78f,13.617f);
        internal static readonly Vector3 Ice=new(0,2.012f,9.35f);
        internal static readonly Vector3 Board=new(3.85f,1.944f,9);
        private readonly Transform root,puck,shutter;
        private readonly Transform[] strikers=new Transform[2],men=new Transform[24],crowns=new Transform[24],marks=new Transform[64],darts=new Transform[20];
        private readonly Renderer[] checkers=new Renderer[24];
        private readonly Renderer[,] lights=new Renderer[2,ClubMatch.Goals];
        private readonly Transform[] wake=new Transform[6];
        private Vector3 lastPuck;
        private int red=-1,blue=-1;
        private readonly Dictionary<int,Material> paints=new();
        private uint drawnHits;
        private const int Coral=0xf64c27,Blue=0x2180e7,Golden=0xffad2b,Light=0xffefd3,Night=0x152842,Glow=0x50ffcb;

        private Material Paint(int color)
        {
            if (!paints.TryGetValue(color,out var m))
            {
                m=paints[color]=new Material(Resources.Load<Shader>("SurfaceKit"));
                m.color=new Color32((byte)(color>>16),(byte)(color>>8),(byte)color,255);
                if (color==Glow || color==Golden) m.SetFloat("_Glow",1.34f);
            }
            return m;
        }

        private static Transform Group(Transform parent,string name)
        {
            var t=new GameObject(name).transform;
            t.SetParent(parent,false);
            return t;
        }

        private Transform Part(Transform parent,Vector3 p,Vector3 size,int color,PrimitiveType shape=PrimitiveType.Cube)
        {
            var g=GameObject.CreatePrimitive(shape);
            var c=g.GetComponent<Collider>(); c.enabled=false; Object.Destroy(c);
            g.transform.SetParent(parent,false);
            g.transform.localPosition=p;
            g.transform.localScale=size;
            g.GetComponent<Renderer>().sharedMaterial=Paint(color);
            return g.transform;
        }

        private Transform Disc(Transform parent,float y,float radius,float height,int color) =>
            Part(parent,Vector3.up*y,new Vector3(2*radius,height*.5f,2*radius),color,PrimitiveType.Cylinder);

        // The raised rim and recessed centre share one mesh across the board.
        private readonly Mesh checker=TurnedPiece();
        private static Mesh TurnedPiece()
        {
            const int slices=32;
            Vector2[] profile={new(0,.002f),new(.051f,.002f),new(.057f,.006f),
                new(.057f,.014f),new(.054f,.017f),new(.057f,.020f),
                new(.057f,.034f),new(.052f,.042f),new(.046f,.042f),
                new(.043f,.038f),new(.038f,.038f),new(.036f,.042f),new(0,.042f)};
            var verts=new List<Vector3>();
            var faces=new List<int>();
            for (int k=0;k<profile.Length;k++)
            for (int i=0;i<slices;i++)
            {
                float a=2*Mathf.PI*i/slices;
                var p=profile[k];
                int v=verts.Count;
                verts.Add(new Vector3(p.x*Mathf.Cos(a),p.y,p.x*Mathf.Sin(a)));
                if (k==0) continue;
                int b=v+(i==slices-1?1-slices:1);
                if (k>1) { faces.Add(v-slices);faces.Add(v);faces.Add(b-slices); }
                if (k<profile.Length-1) { faces.Add(v);faces.Add(b);faces.Add(b-slices); }
            }
            var mesh=new Mesh { name="Turned checker" };
            mesh.SetVertices(verts);
            mesh.SetTriangles(faces,0);
            mesh.RecalculateNormals();
            return mesh;
        }

        internal ClubView(Transform parent)
        {
            root=Group(parent,"Recreation");
            shutter=Group(root,"WC");
            Part(shutter,Vector3.zero,new(1.46f,2.36f,.11f),0x8599aa);
            for(int i=-9;i<=9;i++) Part(shutter,new(0,i*.12f,-.06f),new(1.45f,.015f,.023f),0x4e6674);
            foreach (int s in new[]{-1,1})
            {
                Part(shutter,new(s*.592f,0,-.08f),new(.047f,2.337f,.034f),0x344a52);
                Part(shutter,new(s*.592f,0,-.102f),new(.016f,2.337f,.015f),0xffa128);
                Part(shutter,new(0,s*1.115f,-.092f),new(1.37f,.106f,.052f),0x1c3940);
            }
            Part(shutter,new(0,-.023f,-.083f),new(.477f,.283f,.044f),0x203540);
            Part(shutter,new(0,-.023f,-.112f),new(.422f,.228f,.034f),0xf2651e);
            foreach (int s in new[]{-1,1})
                Part(shutter,new(.058f*s,-.017f,-.143f),new(.164f,.033f,.014f),Light).localRotation=Quaternion.Euler(0,0,-s*37);
            shutter.localPosition=new Vector3(-6.87f,2.25f,11.85f);
            puck=Disc(root,0,.075f,.044f,Night);
            Disc(puck,.618f,.39f,.25f,0x315989);
            Disc(puck,.705f,.21f,.08f,Glow);
            puck.localPosition=PuckPosition(Vector2.zero);
            for (int i=0;i<wake.Length;i++)
            {
                wake[i]=Disc(root,0,.044f,.003f,0x56badb);
                wake[i].gameObject.SetActive(false);
            }
            for (int i=0;i<2;i++)
            {
                var t=strikers[i]=Group(root,"Striker");
                int color=i==0?Coral:Blue;
                float sign=i==0?-1:1;
                for (int k=0;k<ClubMatch.Goals;k++)
                {
                    float z=sign*(1.43f-.142f*k);
                    var lamp=Part(root,Ice+new Vector3(sign*.899f,.001f,z),new(.033f,.006f,.095f),Night);
                    lights[i,k]=lamp.GetComponent<Renderer>();
                }
                Disc(t,.01f,.132f,.022f,Night);
                Disc(t,.027f,.13f,.029f,color);
                Disc(t,.044f,.113f,.009f,Light);
                Disc(t,.051f,.101f,.01f,color);
                Disc(t,.057f,.056f,.085f,color);
                Disc(t,.103f,.069f,.024f,color);
                Disc(t,.116f,.052f,.006f,Light);
            }
            for (int i=0;i<men.Length;i++)
            {
                var m=men[i]=Group(root,"Checker");
                m.gameObject.AddComponent<MeshFilter>().sharedMesh=checker;
                checkers[i]=m.gameObject.AddComponent<MeshRenderer>();
                crowns[i]=Disc(m,.051f,.033f,.018f,Golden);
            }
            for (int i=0;i<64;i++)
            {
                var t=marks[i]=Disc(root,0,.065f,.004f,Glow);
                t.localPosition=Square(i)+Vector3.up*.003f;
                t.gameObject.SetActive(false);
            }
            for (int i=0;i<darts.Length;i++) darts[i]=MakeDart(i%2);
            for (int i=0;i<2;i++) handDarts[i]=MakeDart(i);
        }

        internal static Vector3 Square(int i) => Board+new Vector3(i%8-3.5f,0,i/8-3.5f)*.145f;
        // Keep the picking planes stable. The mesh bottoms meet the ice at 2.000 m
        // and the checkerboard at 1.942 m, independently of the aiming camera.
        private static Vector3 OnIce(Vector2 v) => Ice+new Vector3(v.x,-.011f,v.y);
        private static Vector3 PuckPosition(Vector2 v) => OnIce(v)+Vector3.up*.021f;

        private static float DartDepth(Vector2 hit)
        {
            // Embed the tip in the numbered face, the square backing or the wall.
            if (hit.sqrMagnitude<=.639f*.639f) return .025f;
            if (Mathf.Abs(hit.x)<=.81f && Mathf.Abs(hit.y)<=.81f) return .101f;
            return .177f;
        }
        private uint boardVersion=uint.MaxValue;
        private int previous=-2;
        private int moving=-1,mover=-1;
        private float moveAge=1;
        private readonly Transform[] guides=new Transform[4];
        internal bool Moving => moveAge<.64f;

        internal Vector3 Handle(int side) => strikers[side].localPosition+Vector3.up*.112f;
        internal float HandTarget(int side,out Vector3 target)
        {
            target=Board;
            if (!Moving || side!=mover || moving<0) return 0;
            target=men[moving].localPosition+Vector3.up*.052f;
            return Mathf.SmoothStep(0,1,Mathf.Min(moveAge/.19f,(.64f-moveAge)/.14f));
        }

        // A short magnetic grip extends on distant squares and deep returns.
        // The shaft always ends at the rendered piece, not at the cursor.
        internal void Grip(int index,Vector3 hand,Vector3 contact)
        {
            Vector3 diff=contact-hand;
            float length=diff.magnitude;
            if (length<.046f) return;
            bool board=index<2;
            var grip=guides[index];
            if (grip==null)
            {
                grip=guides[index]=Group(root,"Magnetic grip");
                int color=board?Golden:index==2?Coral:Blue;
                Disc(grip,0,.011f,1,Light);
                Disc(grip,0,board?.016f:.023f,1,color);
                Disc(grip,0,.022f,.095f,Night);
                Disc(grip,0,.025f,.016f,Glow);
                Disc(grip,0,board?.024f:.038f,.021f,color);
            }
            grip.localPosition=hand;
            grip.localRotation=Quaternion.FromToRotation(Vector3.up,diff);
            float sleeve=Mathf.Min(length*.66f,board?.185f:.36f);
            void Extend(Transform part,float span)
            {
                var scale=part.localScale;
                scale.y=span*.5f;
                part.localScale=scale;
                part.localPosition=Vector3.up*scale.y;
            }
            Extend(grip.GetChild(0),length);
            Extend(grip.GetChild(1),sleeve);
            grip.GetChild(2).localPosition=Vector3.up*.013f;
            grip.GetChild(3).localPosition=Vector3.up*sleeve;
            grip.GetChild(4).localPosition=Vector3.up*length;
            grip.gameObject.SetActive(true);
        }

        private void DrawHockey(ClubMatch game,HockeyMotion motion,float dt)
        {
            if (red!=game.Points[0] || blue!=game.Points[1])
            {
                red=game.Points[0]; blue=game.Points[1];
                for (int k=0;k<ClubMatch.Goals;k++)
                {
                    lights[0,k].sharedMaterial=Paint(k<red?Coral:0x9baebd);
                    lights[1,k].sharedMaterial=Paint(k<blue?Blue:0x9baebd);
                }
            }
            for (int i=0;i<2;i++) strikers[i].localPosition=OnIce(motion.Handles[i]);
            var spot=OnIce(motion.Puck)+Vector3.up*.004f;
            puck.localPosition=PuckPosition(motion.Puck);
            bool reset=!game.Playing || game.Delay>0 || (spot-lastPuck).sqrMagnitude>.6f;
            lastPuck=spot;
            float follow=1-Mathf.Exp(-45*dt);
            for(int i=0;i<wake.Length;i++)
            {
                var dot=wake[i];
                dot.localPosition=reset?spot:Vector3.Lerp(dot.localPosition,spot,follow);
                float size=(1-i*.14f)*Mathf.Min(.09f,(lastPuck-dot.localPosition).magnitude);
                dot.localScale=new Vector3(size,.0015f,size);
                dot.gameObject.SetActive(size>.008f);
                spot=dot.localPosition;
            }
        }

        internal void Draw(StationClub club,int selected,bool showingBoard,float dt)
        {
            var pos=shutter.localPosition;
            pos.y=Mathf.MoveTowards(pos.y,club.Open?4.62f:2.25f,dt*4.5f);
            shutter.localPosition=pos;
            DrawHockey(club.Games[0],club.VisibleIce,dt);
            foreach (var guide in guides) if (guide!=null) guide.gameObject.SetActive(false);
            var game=club.Games[1];
            if (!showingBoard) selected=-2;
            if (game.Version!=boardVersion)
            {
                moving=mover=-1;
                moveAge=1;
                if (boardVersion!=uint.MaxValue && (uint)game.MoveFrom<64 && (uint)game.MoveTo<64 &&
                    game.Board.Cells[game.MoveTo]!=0)
                {
                    mover=(game.Board.Cells[game.MoveTo]-1)%2;
                    moveAge=0;
                }
            }
            if (previous!=selected || game.Version!=boardVersion)
            {
                previous=selected;
                boardVersion=game.Version;
                foreach (var m in marks) m.gameObject.SetActive(false);
                int count=0;
                for (int i=0;i<64;i++)
                {
                    int id=game.Board.Cells[i];
                    if (id==0 || (game.Board.Taken&(1UL<<i))!=0 || count>=24) continue;
                    men[count].localPosition=Square(i)+Vector3.up*(i==selected?.029f:-.004f);
                    if (i==game.MoveTo) moving=count;
                    checkers[count].sharedMaterial=Paint(id%2==1?Light:Night);
                    men[count].gameObject.SetActive(true);
                    crowns[count].gameObject.SetActive(id>=3);
                    count++;
                }
                for (;count<24;count++) men[count].gameObject.SetActive(false);
                if (showingBoard)
                    foreach (var move in game.Board.Moves)
                        if (selected<0 || move.from==selected) marks[selected<0?move.from:move.to].gameObject.SetActive(true);
            }
            if (Moving && moving>=0)
            {
                moveAge+=dt;
                float t=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.19f,.50f,moveAge));
                float lift=Mathf.Abs(game.MoveTo-game.MoveFrom)>9?.082f:.018f;
                men[moving].localPosition=Vector3.Lerp(Square(game.MoveFrom),Square(game.MoveTo),t)
                    +Vector3.up*(lift*Mathf.Sin(Mathf.PI*t)-.004f);
            }
            DrawDarts(club.Games[2],dt);
        }

        internal bool CanPass => shutter.localPosition.y>4.21f;
        public void Dispose()
        {
            foreach (var m in paints.Values) Object.Destroy(m);
            practicePlayer?.Dispose();
            Object.Destroy(checker);
            Object.Destroy(root.gameObject);
        }
    }
}
