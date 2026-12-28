using System;
using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;

namespace LittlePlanet.PlanetSystem
{
    // Pieces are world geometry. All observers see the same table as the participants.
    internal sealed class ClubView : IDisposable
    {
        internal static readonly Vector3 Target=new(-3,2.78f,13.617f);
        internal static readonly Vector3 Ice=new(0,2.012f,9.35f);
        internal static readonly Vector3 Board=new(3.85f,1.944f,9);
        private readonly Transform root,puck,shutter;
        private readonly Transform[] strikers=new Transform[2],men=new Transform[24],crowns=new Transform[24],marks=new Transform[64],darts=new Transform[20];
        private readonly Renderer[] checkers=new Renderer[24];
        private readonly Dictionary<int,Material> paints=new();
        private int lastThrows;
        private float flying;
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
            puck.localPosition=PuckPosition(Vector2.zero);
            for (int i=0;i<2;i++)
            {
                var t=strikers[i]=Group(root,"Striker");
                int color=i==0?Coral:Blue;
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
            for (int i=0;i<20;i++)
            {
                var dart=darts[i]=Group(root,"Dart");
                Part(dart,new(0,0,-.098f),new(.009f,.009f,.195f),Light);
                Part(dart,new(0,0,-.064f),new(.016f,.016f,.071f),Night);
                for(int j=0;j<2;j++)
                    Part(dart,new(0,0,-.164f),new(.048f,.006f,.068f),i%2==0?Coral:Blue).localRotation=Quaternion.Euler(0,0,90*j+45);
                dart.gameObject.SetActive(false);
            }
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

        internal void Draw(StationClub club,int selected,bool showingBoard,float dt)
        {
            var pos=shutter.localPosition;
            pos.y=Mathf.MoveTowards(pos.y,club.Open?4.62f:2.25f,dt*4.5f);
            shutter.localPosition=pos;
            var h=club.Games[0];
            for (int i=0;i<2;i++) strikers[i].localPosition=OnIce(h.Handles[i]);
            puck.localPosition=PuckPosition(h.Puck);
            var game=club.Games[1];
            if (!showingBoard) selected=-2;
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
            var d=club.Games[2];
            if (d.Throws!=lastThrows)
            {
                if (d.Throws<lastThrows) foreach (var dart in darts) dart.gameObject.SetActive(false);
                lastThrows=d.Throws;
                flying=0;
            }
            if (lastThrows>0 && lastThrows<=20)
            {
                var dart=darts[lastThrows-1];
                dart.gameObject.SetActive(true);
                flying=Mathf.Min(1,flying+dt*3.3f);
                Vector3 end=Target+new Vector3(d.Hit.x,d.Hit.y,DartDepth(d.Hit));
                Vector3 start=Target+new Vector3(.21f,-.13f,-2.38f);
                dart.localPosition=Vector3.Lerp(start,end,flying)+Vector3.up*(.7f*flying*(1-flying));
                dart.localRotation=Quaternion.LookRotation(end-start+Vector3.up*(.7f*(1-2*flying)));
            }
        }

        private Transform held;
        internal void HoldDart(bool visible,int side)
        {
            if (visible && held==null)
            {
                held=Object.Instantiate(darts[side],root);
                held.name="Held dart";
                held.localPosition=Target+new Vector3(.218f,-.06f,-2.28f);
                held.localRotation=Quaternion.Euler(-19,-38,0);
                held.localScale=Vector3.one*.59f;
            }
            if (held!=null) held.gameObject.SetActive(visible);
        }

        internal bool CanPass => shutter.localPosition.y>4.21f;
        public void Dispose()
        {
            foreach (var m in paints.Values) Object.Destroy(m);
            Object.Destroy(checker);
            Object.Destroy(root.gameObject);
        }
    }
}
