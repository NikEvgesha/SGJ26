using System.Collections.Generic;
using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    // One connected surface. Welding and refinement run only when the shell is created.
    internal sealed class IceShellTopology
    {
        public readonly List<Vector3> Points;
        public readonly List<Vector3> Normals;
        public readonly List<int> Indices;
        private readonly Dictionary<Vector2Int, int> midpoints;
        private readonly float band;

        public IceShellTopology(List<Vector3> surface, List<int> triangles, float latitudeLimit)
        {
            band = latitudeLimit + 0.002f;
            int capacity = triangles.Count * 3;
            Points = new List<Vector3>(capacity);
            Normals = new List<Vector3>(capacity);
            Indices = new List<int>(capacity * 6);
            midpoints = new Dictionary<Vector2Int, int>(capacity);

            var welded = new Dictionary<Vector3, int>(surface.Count);
            var map = new int[surface.Count];
            for (int i = 0; i < surface.Count; i++)
            {
                var point = surface[i];
                if (!welded.TryGetValue(point, out int index))
                {
                    index = Points.Count;
                    welded.Add(point, index);
                    Points.Add(point);
                    Normals.Add(Vector3.zero);
                }
                map[i] = index;
            }

            for (int i = 0; i < triangles.Count; i += 3)
            {
                int a = map[triangles[i]], b = map[triangles[i + 1]], c = map[triangles[i + 2]];
                var n = Vector3.Cross(Points[b] - Points[a], Points[c] - Points[a]);
                Normals[a] += n;
                Normals[b] += n;
                Normals[c] += n;
            }
            int coarseCount = Points.Count;
            for (int i = 0; i < coarseCount; i++) Normals[i] = Normals[i].normalized;
            // Keep the sample spacing comparable when using lower resolution terrain.
            // Aim for ~1M triangles per sphere if it were all equator. Each pass
            // quadruples density only in the playable band (~260k at +/-15 degrees).
            float ratio = 1_000_000f / (triangles.Count / 3f);
            int levels = Mathf.Clamp(Mathf.RoundToInt(Mathf.Log(ratio, 4f)), 0, 6);
            for (int i = 0; i < triangles.Count; i += 3)
                Refine(map[triangles[i]], map[triangles[i + 1]], map[triangles[i + 2]], levels);
        }

        // Both sides of an edge make the same split decision, including along the
        // transition from the dense equator to the coarse polar caps.
        private int Split(int a, int b)
        {
            var p = Points[a];
            var q = Points[b];
            if (p.y * q.y > 0 && Mathf.Abs(p.y) > band * p.magnitude && Mathf.Abs(q.y) > band * q.magnitude)
                return -1;

            var key = new Vector2Int(Mathf.Min(a, b), Mathf.Max(a, b));
            if (midpoints.TryGetValue(key, out int index)) return index;
            index = Points.Count;
            midpoints.Add(key, index);
            Points.Add((p + q) * 0.5f);
            Normals.Add((Normals[a] + Normals[b]).normalized);
            return index;
        }

        private void Refine(int a, int b, int c, int levels)
        {
            if (levels > 0)
            {
                int ab = Split(a, b), bc = Split(b, c), ca = Split(c, a);
                int next = levels - 1;
                if (ab >= 0 && bc >= 0 && ca >= 0)
                {
                    Refine(a, ab, ca, next);
                    Refine(ab, b, bc, next);
                    Refine(ca, bc, c, next);
                    Refine(ab, bc, ca, next);
                    return;
                }
                // Outside the band at least two vertices share a hemisphere.
                // With a single vertex in the band, exactly two edges are split.
                if (ab >= 0 || bc >= 0 || ca >= 0)
                {
                    if (ab < 0) RefineBoundary(c, a, b, ca, bc, next);
                    else if (bc < 0) RefineBoundary(a, b, c, ab, ca, next);
                    else RefineBoundary(b, c, a, bc, ab, next);
                    return;
                }
            }
            Indices.Add(a);
            Indices.Add(b);
            Indices.Add(c);
        }

        private void RefineBoundary(int a, int b, int c, int ab, int ac, int next)
        {
            Refine(a, ab, ac, next);
            Refine(ab, b, c, next);
            Refine(ab, c, ac, next);
        }
    }
}
