using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace LittlePlanet.PlanetSystem
{
    internal sealed partial class IceVolume
    {
        // One small draw per wet block only. Reuse the upload buffers for all
        // players, and rebuild once per simulation tick rather than per splash.
        private Material plants;
        private readonly List<Vector3> shoots=new();
        private readonly List<Vector4> foliage=new();
        private readonly List<int> leaves=new();
        private readonly float[] moisture=new float[Slab];
        private static readonly int SeaLevel=Shader.PropertyToID("_SeaLevel");

        private bool FlushSoil(double deadline)
        {
            while (pendingPlants.Count>0)
            {
                int id=pendingPlants.Dequeue();
                var plot=gardens[id];
                plot.pending=false;
                if (!Planted(id) && GroundField(id) is { } field) DrawSoil(id,plot,field);
                if (Time.realtimeSinceStartupAsDouble>=deadline) break;
            }
            if (seedBlock>=0) DrawTree();
            if (plants!=null) plants.SetFloat(SeaLevel,planet.CurrentWaterRadius);
            return pendingPlants.Count==0;
        }

        private void PlantVertex(Vector3 p,float growth,float height,float variation,float datum)
        {
            shoots.Add(p);
            foliage.Add(new Vector4(growth,height,variation,datum));
        }

        private void Triangle(int a,int b,int c)
        {
            leaves.Add(a); leaves.Add(b); leaves.Add(c);
        }

        private void DrawSoil(int id,Plot plot,short[] field)
        {
            if (plants==null) plants=new Material(Resources.Load<Shader>("CondensateGrowth"));
            if (plot.mesh==null)
            {
                plot.root=new GameObject("Irrigated soil");
                plot.root.transform.SetParent(root.transform,false);
                plot.mesh=new Mesh { name="Moss and shoots" };
                plot.mesh.MarkDynamic();
                plot.root.AddComponent<MeshFilter>().sharedMesh=plot.mesh;
                var renderer=plot.root.AddComponent<MeshRenderer>();
                renderer.sharedMaterial=plants;
                renderer.shadowCastingMode=ShadowCastingMode.Off;
            }
            shoots.Clear();
            foliage.Clear();
            leaves.Clear();
            System.Array.Clear(moisture,0,Slab);
            ref var q=ref blocks[id];
            var normal=SeaNormal(q);
            // Average adjacent centres for a continuous ground patch; duplicate
            // the boundary sample so a filled seam does not become a bare stripe.
            for (int y=0;y<Cells;y++)
            for (int x=0;x<Cells;x++)
            {
                int k=y*Cells+x;
                if (plot.cover[k]==0 || !Exposed(field,x,y)) continue;
                float amount=plot.cover[k]/(float)ushort.MaxValue;
                int i=y*Width+x;
                moisture[i]+=amount;
                moisture[i+1]+=amount;
                moisture[i+Width]+=amount;
                moisture[i+Width+1]+=amount;
            }
            for (int y=0;y<Width;y++)
            {
                var left=Vector3.LerpUnclamped(q.a.floor,q.d.floor,y/(float)Cells);
                var right=Vector3.LerpUnclamped(q.b.floor,q.c.floor,y/(float)Cells);
                for (int x=0;x<Width;x++)
                {
                    var floor=Vector3.LerpUnclamped(left,right,x/(float)Cells);
                    int i=y*Width+x;
                    float amount=moisture[i]*(y==0 || y==Cells ? 1 : .5f)*(x==0 || x==Cells ? 1 : .5f);
                    PlantVertex(floor,amount,0,0,Vector3.Dot(floor,normal));
                    if (x==0 || y==0) continue;
                    Triangle(i-Width-1,i-Width,i);
                    Triangle(i-Width-1,i,i-1);
                }
            }
            // Stable per-cell seeds ensure that leaf directions survive saves,
            // packet batching, retransmission and joining a crew mid-shift.
            for (int y=0;y<Cells;y++)
            for (int x=0;x<Cells;x++)
            {
                int k=y*Cells+x;
                float amount=plot.cover[k]/(float)ushort.MaxValue;
                if (amount<=SproutThreshold || !Exposed(field,x,y)) continue;
                var p=Centre(q,x,y);
                var up=p.normalized;
                var tangent=Vector3.Cross(Vector3.up,up).normalized;
                var across=Vector3.Cross(up,tangent);
                uint seed=unchecked((uint)(id*SoilCount+k+1)*2654435761u);
                float phase=(seed>>16)*(2*Mathf.PI/65536);
                float hue=(seed&255)/255f;
                float height=(.066f+.085f*hue)*Mathf.InverseLerp(SproutThreshold,1,amount);
                float datum=Vector3.Dot(p,normal);
                var offset=(tangent*Mathf.Cos(phase)+across*Mathf.Sin(phase))*.027f;
                // Offset within the terrain triangle's plane, never off the bed.
                var plane=Vector3.Cross(q.b.floor-q.a.floor,q.d.floor-q.a.floor).normalized;
                p+=Vector3.ProjectOnPlane(offset,plane);
                for (int j=0;j<3;j++)
                {
                    float a=phase+j*2.39996f;
                    Vector3 outwards=tangent*Mathf.Cos(a)+across*Mathf.Sin(a);
                    Vector3 mid=p+height*(.51f*up+.11f*outwards);
                    Vector3 tip=p+height*((1-.17f*j)*up+(.27f+.112f*j)*outwards);
                    Vector3 side=Vector3.Cross(up,outwards)*(.107f*height);
                    int v=shoots.Count;
                    PlantVertex(p-side*.37f,amount,1,hue,datum);
                    PlantVertex(p+side*.37f,amount,1,hue,datum);
                    PlantVertex(mid-side,amount,1.52f,hue,datum);
                    PlantVertex(mid+side,amount,1.52f,hue,datum);
                    PlantVertex(tip,amount,2,hue,datum);
                    Triangle(v,v+1,v+3);
                    Triangle(v,v+3,v+2);
                    Triangle(v+2,v+3,v+4);
                }
            }
            plot.mesh.Clear();
            plot.mesh.SetVertices(shoots);
            plot.mesh.SetUVs(0,foliage);
            plot.mesh.SetTriangles(leaves,0);
        }
    }
}
