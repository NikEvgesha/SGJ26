using UnityEngine;
using UnityEngine.UI;

namespace LittlePlanet.PlanetSystem
{
    // North-up survey. Blue marks potential basins, not live scanner results.
    // The expanded chart uses an equal-area projection to fit both poles and
    // keep the four equatorial sites far enough apart to pick with the mouse.
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class LandingChart : MaskableGraphic
    {
        internal const float Width=920, Height=96, WorldHeight=192;
        internal bool Global;
        private const float Step=Width/360;
        internal static Vector2 Point(Vector3 n,bool global=false)
        {
            n.Normalize();
            return new Vector2(Mathf.Atan2(n.x,n.z)*Mathf.Rad2Deg*Step,
                global ? n.y*WorldHeight*.5f : Mathf.Asin(n.y)*Mathf.Rad2Deg*Step);
        }

        internal static Color Accent(Vector3 local) => SurfaceBiome.At(local) switch
        {
            SurfaceBiome.Kind.Tropics=>new Color(.28f,.92f,.73f),
            SurfaceBiome.Kind.Desert=>new Color(1,.60f,.34f),
            SurfaceBiome.Kind.Woodland=>new Color(.43f,.81f,.50f),
            SurfaceBiome.Kind.Tundra=>new Color(.57f,.85f,1),
            SurfaceBiome.Kind.PolarGarden=>new Color(.84f,.69f,1),
            _=>new Color(.81f,.92f,.44f)
        };

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var planet=Expedition.Current.Surface;
            if (planet==null) return;
            var map=PlanetLayout.Active;
            foreach (var tile in planet.Tiles)
            {
                var center=Point(tile.Center,Global);
                if (!Global && Mathf.Abs(center.y)>Height*.5f+14) continue;
                float h=map.GroundRadius(tile.Index)-map.WaterRadius;
                Color color=h<0 ? new Color(.18f,.67f,.92f) :
                    Color.Lerp(new Color(.04f,.12f,.17f),Accent(tile.Center),.18f+.37f*Mathf.Clamp01(h/5));
                if (!Global && Mathf.Abs(center.y)>PlanetLayout.Latitude*Step) color*=new Color(.6f,.6f,.65f);
                Patch(tile,center.x,color,mesh);
                if (Mathf.Abs(center.x)>Width*.5f-14)
                    Patch(tile,center.x-Mathf.Sign(center.x)*Width,color,mesh);
            }
        }

        private void Patch(Tile tile,float x,Color tint,VertexHelper mesh)
        {
            float half=(Global ? WorldHeight : Height)*.5f;
            int first=mesh.currentVertCount;
            for (int i=0;i<tile.Corners.Count;i++)
            {
                var p=Point(tile.Corners[i],Global);
                p.x+=Mathf.Round((x-p.x)/Width)*Width;
                p.x=Mathf.Clamp(Mathf.Lerp(x,p.x,.94f),-Width*.5f,Width*.5f);
                p.y=Mathf.Clamp(p.y,-half,half);
                mesh.AddVert(p,tint,Vector2.zero);
                if (i>=2) mesh.AddTriangle(first,first+i-1,first+i);
            }
        }
    }
}
