using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    internal sealed partial class StationView
    {
        private readonly Transform[] seals=new Transform[4],jets=new Transform[8];
        private Transform tender,curtain;
        private Material field;
        private Material hullPaint,padPaint,solePaint;
        private readonly Door museum=new(),garden=new();

        // Two overlapping leaves on parallel tracks slide into a pocket above each entrance.
        private sealed class Door
        {
            private Transform lower,upper;
            private float slide;
            internal bool Clear => slide>=.94f;
            internal void Bind(Transform model,string section)
            {
                lower=model.Find(section+"Leaf0");
                upper=model.Find(section+"Leaf1");
            }
            internal void Set(bool open,float dt)
            {
                float t=Mathf.MoveTowards(slide,open ? 1 : 0,dt/.79f);
                if (slide==t) return;
                slide=t;
                float height=Mathf.SmoothStep(0,3.108f,t);
                lower.localPosition=Vector3.up*height;
                upper.localPosition=Vector3.up*Mathf.Max(0,height-1.54f);
            }
        }
        internal void UpdateDoors(StationClub club,float dt)
        {
            museum.Set(club.MuseumOpen,dt);
            garden.Set(club.GardenOpen,dt);
        }

        private void BindDock(Transform model,MeshRenderer floor,Transform pod)
        {
            museum.Bind(model,"Archive");
            garden.Bind(model,"Garden");
            for (int i=0;i<4;i++) seals[i]=model.Find("Seal"+i);
            tender=pod;
            hullPaint=pod.GetComponentInChildren<MeshRenderer>().sharedMaterial;
            padPaint=model.Find("Launch").GetComponent<MeshRenderer>().sharedMaterial;
            solePaint=floor.sharedMaterial;
            // The pressure curtain stays across the outer mouth while the inner shutters lift.
            field=Own(new Material(Resources.Load<Shader>("DockField")));
            curtain=Render(Own(new Mesh {
                name="Pressure curtain",
                vertices=new Vector3[]{new(-3.16f,-2.5f),new(3.16f,-2.5f),new(3.16f,2.5f),new(-3.16f,2.5f)},
                triangles=new[]{0,1,2,0,2,3}
            }),field);
            curtain.localPosition=new Vector3(pad.x,2.51f,-13.38f);
            curtain.gameObject.SetActive(false);
            var plasma=Own(new Material(Resources.Load<Shader>("Exhaust")));
            // Unit cone along +Z with a soft, flared core. All eight bells share one mesh.
            const int sides=18;
            var points=new Vector3[sides*2];
            var faces=new int[sides*6];
            for(int i=0;i<sides;i++)
            {
                float a=2*Mathf.PI*i/sides;
                points[i]=new Vector3(Mathf.Cos(a),Mathf.Sin(a),0);
                points[i+sides]=points[i]*.4f+Vector3.forward;
                int j=(i+1)%sides,k=i*6;
                faces[k]=i;faces[k+1]=j;faces[k+2]=i+sides;
                faces[k+3]=j;faces[k+4]=j+sides;faces[k+5]=i+sides;
            }
            var cone=Own(new Mesh { name="Ion exhaust",vertices=points,triangles=faces });
            for (int i=0;i<jets.Length;i++)
            {
                bool lift=i>=4;
                float s=(i&1)==0 ? 1 : -1;
                var jet=jets[i]=Render(cone,plasma);
                jet.SetParent(tender,false);
                jet.localPosition=lift ? new Vector3(s*.66f,.355f,i>=6 ? .84f : -.84f)
                     : new Vector3(s*1.05f,i>=2 ? 2.2f : 1.27f,-2.49f);
                jet.localRotation=Quaternion.Euler(lift?90:0,lift?0:180,0);
                jet.gameObject.SetActive(false);
            }
        }

        internal const float ArrivalDuration=3.2f;

        private static float Ease(float start,float end,float t) =>
            Mathf.SmoothStep(0,1,Mathf.InverseLerp(start,end,t));

        // The cabin faces local +Z. Cross the entire tunnel facing the pad, then
        // yaw over the pad to put the hatch back on the crew side before landing.
        internal static (float distance,float lift,float stow,float gate,Quaternion rotation) Approach(float t)
        {
            float u=Mathf.Clamp01(t/.51f);
            float distance=21.8f*(1-u)*(1-u)*(1+u);
            float turn=Ease(.422f,.789f,t);
            var rotation=turn>=1 ? orientation : Quaternion.Euler(0,-180*turn,0);
            return (distance,1-Ease(.808f,.973f,t),1-Ease(.79f,.916f,t),1-Ease(.386f,.759f,t),rotation);
        }

        internal void Fly(float progress,bool arriving)
        {
            float t=Mathf.Clamp01(progress);
            float distance,lift,retract,gate,verticalThrust,mainThrust;
            Quaternion rotation;
            if (arriving)
            {
                (distance,lift,retract,gate,rotation)=Approach(t);
                mainThrust=1-Ease(.08f,.317f,t);
                verticalThrust=Ease(.052f,.238f,t)*(1-Ease(.884f,.992f,t));
            }
            else
            {
                float travel=Mathf.InverseLerp(.345f,1,t);
                distance=21.8f*travel*travel;
                lift=Ease(.073f,.4f,t);
                retract=Ease(.193f,.415f,t);
                gate=Ease(0,.456f,t);
                rotation=orientation;
                mainThrust=Ease(.274f,.484f,t);
                verticalThrust=Ease(.021f,.145f,t)*(1-Ease(.674f,.945f,t));
            }
            for (int i=0;i<seals.Length;i++)
                seals[i].localPosition=Vector3.up*Mathf.Max(0,gate*5.06f-i*1.25f);
            tender.SetLocalPositionAndRotation(pad+new Vector3(0,.027f+lift*.75f,-distance),rotation);
            var side=rotation*Vector3.right;
            var axes=new Vector4(pad.x,pad.z,side.x,side.z);
            padPaint.SetVector("_Launch",axes);
            solePaint.SetVector("_Launch",axes);
            if (curtain.gameObject.activeSelf!=(gate>0)) curtain.gameObject.SetActive(gate>0);
            field.SetFloat("_Offset",tender.localPosition.z-curtain.localPosition.z);
            hullPaint.SetFloat("_Stow",retract);
            var flight=new Vector4(distance,lift,gate,arriving ? 1-t : t);
            padPaint.SetVector("_Departure",flight);
            solePaint.SetVector("_Departure",flight);
            for (int i=0;i<jets.Length;i++)
            {
                bool vertical=i>=4;
                float thrust=vertical ? verticalThrust : mainThrust;
                bool on=thrust>.01f;
                var jet=jets[i];
                if (on!=jet.gameObject.activeSelf) jet.gameObject.SetActive(on);
                if (!on) continue;
                float width=(vertical ? .169f : .23f)*thrust;
                float length=(vertical ? .328f+lift*.68f : 2.06f)*thrust;
                jet.localScale=new Vector3(width,width,length*(.96f+.039f*Mathf.Sin(57*t+i*19)));
            }
            if (arriving)
            {
                // Let the nose clear the frame before tracking sideways to the hatch.
                float track=Ease(.051f,.512f,t),arc=Ease(.452f,.985f,t);
                Camera.transform.position=pad+new Vector3(Mathf.Lerp(1.47f,-6.92f,track),
                    3.12f+.42f*track-.58f*arc,Mathf.Lerp(-3.77f,2.79f,track)-3.71f*arc);
                Camera.transform.LookAt(pad+new Vector3(0,1.69f+.7f*lift,-distance-.18f));
                Camera.fieldOfView=Mathf.Lerp(34,54,track);
            }
            else
            {
                float pan=Ease(.21f,.87f,t);
                Camera.transform.position=pad+new Vector3(-6.33f*(1-pan)-.38f+1.96f*Ease(.7f,1,t),2.93f+.62f*pan,
                    2.94f-6.15f*Ease(.648f,1,t));
                Camera.transform.LookAt(pad+new Vector3(.02f,1.87f+.631f*lift,-1.35f-distance*.93f));
                Camera.fieldOfView=Mathf.Lerp(64,45,Ease(.62f,1,t));
            }
        }
    }

    internal sealed partial class StationScene
    {
        internal bool DockReady => view!=null && crew!=null;

        internal void Transit(float t,bool arriving)
        {
            if (canvas.gameObject.activeSelf)
            {
                canvas.gameObject.SetActive(false);
                playerView.Hide();
                crew.Visible(false);
                focused=false;
                Cursor.lockState=CursorLockMode.None;
                Cursor.visible=false;
            }
            view.Fly(t,arriving);
            if (arriving && t>=1)
            {
                canvas.gameObject.SetActive(true);
                crew.Visible(true);
                view.Camera.fieldOfView=Expedition.Fov;
                PlaceDeckCamera();
            }
        }
    }
}
