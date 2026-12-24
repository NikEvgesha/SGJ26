using System.Collections.Generic;
using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    // One texel grid for terrain, visible holes and the two growth channels.
    // Longitude wraps. Store only the playable band plus a margin for edge tiles.
    internal sealed class GrowthMap
    {
        public const int Width = 4096;
        public const float Scale = Width / (2 * Mathf.PI);
        public readonly int Height;
        public readonly float[] Bed;
        private readonly Vector2[] longitude = new Vector2[Width];

        public sealed class Layer
        {
            public readonly bool[] open;
            public readonly ushort[] coverage; // low byte moss, high byte grass (RG16)

            public Layer(int size)
            {
                open = new bool[size];
                coverage = new ushort[size];
            }
        }

        public GrowthMap(Vector3[] ground, List<int> triangles, float latitude)
        {
            Height = 2 * Mathf.CeilToInt(Scale * Mathf.Min(1, Mathf.Sin(latitude * Mathf.Deg2Rad) + 0.12f));
            Bed = new float[Width * Height];
            for (int x = 0; x < Width; x++)
            {
                float angle = (x + 0.5f) / Scale;
                longitude[x] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            }
            for (int i = 0; i < triangles.Count; i += 3)
            {
                var a = ground[triangles[i]];
                var b = ground[triangles[i+1]];
                var c = ground[triangles[i+2]];
                // Ocean vertices have the same directions as the terrain. The level
                // where both planes intersect is the harmonic mean of their radii.
                Raster(null, a.normalized, b.normalized, c.normalized,
                    new Vector3(1/a.magnitude, 1/b.magnitude, 1/c.magnitude));
            }
        }

        public static int Index(int x, int y) => y * Width + (x & (Width - 1));
        public static int Column(Vector3 d) => Mathf.FloorToInt(Mathf.Atan2(d.z, d.x) * Scale);
        public int Row(Vector3 d) => Mathf.FloorToInt(d.y * Scale) + Height/2;

        public Vector3 Direction(int x, int y)
        {
            float h = (y + 0.5f - Height/2) / Scale;
            var pair = longitude[x & (Width - 1)] * Mathf.Sqrt(Mathf.Max(0, 1 - h*h));
            return new Vector3(pair.x, h, pair.y);
        }

        // Ice can only recede. Rasterize the newly exposed parts of changed
        // triangles, using the same interpolated clip threshold as IceShell.shader.
        public void Raster(Layer layer, Vector3 a, Vector3 b, Vector3 c, Vector3 values)
        {
            int x = Column(a);
            int bx = (Column(b) - x + Width/2 & (Width-1)) - Width/2;
            int cx = (Column(c) - x + Width/2 & (Width-1)) - Width/2;
            int minX = x + Mathf.Min(0, Mathf.Min(bx,cx)) - 1;
            int maxX = x + Mathf.Max(0, Mathf.Max(bx,cx)) + 1;
            int ay = Row(a.normalized), by = Row(b.normalized), cy = Row(c.normalized);
            int minY = Mathf.Max(0, Mathf.Min(ay, Mathf.Min(by,cy)) - 1);
            int maxY = Mathf.Min(Height-1, Mathf.Max(ay, Mathf.Max(by,cy)) + 1);
            var u = Vector3.Cross(b,c);
            var v = Vector3.Cross(c,a);
            var w = Vector3.Cross(a,b);
            float sign = Mathf.Sign(Vector3.Dot(u,a));
            for (int row = minY; row <= maxY; row++)
            for (int col = minX; col <= maxX; col++)
            {
                int id = Index(col,row);
                if (layer != null && layer.open[id]) continue;
                var d = Direction(col,row);
                float wa = sign * Vector3.Dot(d,u);
                float wb = sign * Vector3.Dot(d,v);
                float wc = sign * Vector3.Dot(d,w);
                if (wa < 0 || wb < 0 || wc < 0) continue;
                float sum = wa + wb + wc;
                float value = wa*values.x + wb*values.y + wc*values.z;
                if (layer == null) Bed[id] = sum/value;
                else if (value >= sum * 0.9999f) layer.open[id] = true;
            }
        }
    }
}
