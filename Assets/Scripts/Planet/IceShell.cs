using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace LittlePlanet.PlanetSystem
{
    // A single radial height field. Geographic bins only order the vertex buffer;
    // they do not split the mesh, control brush placement or quantize its outline.
    internal sealed class IceShell : IDisposable
    {
        private const int Columns = 128;
        private const int Rows = 48;
        private const float Turn = 2 * Mathf.PI;
        // Chord lengths on the unit sphere, independent of terrain and tile density.
        private const float SmallRadius = 0.016f;
        private const float LargeRadius = 0.065f;
        private static readonly int BrushId = Shader.PropertyToID("_Brush");
        private static readonly int ActiveId = Shader.PropertyToID("_Heating");

        private struct Sample
        {
            public Vector3 direction;
            public float radius;
            public float area;
        }

        private struct Vertex
        {
            public Vector3 position;
            public Vector3 normal;
            public float depth;
        }

        private readonly GameObject root;
        private readonly Mesh mesh;
        private readonly Material material;
        private readonly Planet planet;
        private readonly float thickness;
        private readonly float limit;
        private readonly int[] offsets = new int[Columns * Rows + 1];
        private readonly Sample[] samples;
        private readonly Vertex[] vertices;
        private readonly GrowthMap map;
        private readonly GrowthMap.Layer layer;
        private readonly int[] faces, firstCorner, nextCorner;
        private float credit;
        private double meltedArea;
        private readonly double accessibleArea;
        public float MeltFraction => accessibleArea > 0 ? (float)(meltedArea / accessibleArea) : 0f;
        private Vector3 previous;

        public IceShell(Planet planet, List<Vector3> surface, List<int> triangles, float thickness, float latitudeLimit,
            GrowthMap map, GrowthMap.Layer layer)
        {
            this.map = map;
            this.layer = layer;
            this.planet = planet;
            this.thickness = thickness;
            limit = latitudeLimit;
            var topology = new IceShellTopology(surface, triangles, limit);
            int count = topology.Points.Count;
            samples = new Sample[count];
            vertices = new Vertex[count];

            // Counting sort, so even a long stroke updates just a few contiguous ranges.
            var bins = new int[count];
            for (int i = 0; i < count; i++)
            {
                var d = topology.Points[i].normalized;
                bins[i] = Row(d.y) * Columns + (Column(d) & (Columns - 1));
                offsets[bins[i] + 1]++;
            }
            for (int i = 1; i < offsets.Length; i++) offsets[i] += offsets[i - 1];
            var next = (int[])offsets.Clone();
            var remap = new int[count];
            for (int i = 0; i < count; i++)
            {
                int dst = next[bins[i]]++;
                remap[i] = dst;
                var p = topology.Points[i];
                samples[dst] = new Sample { direction = p.normalized, radius = p.magnitude };
                vertices[dst] = new Vertex { position = p, normal = topology.Normals[i] };
            }

            var indices = topology.Indices;
            for (int i = 0; i < indices.Count; i += 3)
            {
                int a = indices[i] = remap[indices[i]];
                int b = indices[i + 1] = remap[indices[i + 1]];
                int c = indices[i + 2] = remap[indices[i + 2]];
                var origin = samples[a].direction;
                float share = Vector3.Cross(samples[b].direction - origin, samples[c].direction - origin).magnitude / 6f;
                samples[a].area += share;
                samples[b].area += share;
                samples[c].area += share;
            }

            foreach (var sample in samples)
                if (Mathf.Abs(sample.direction.y) <= limit) accessibleArea += sample.area;

            // Adjacency lets a stamp update only the triangles sharing a moving vertex.
            faces = indices.ToArray();
            firstCorner = new int[count];
            nextCorner = new int[faces.Length];
            Array.Fill(firstCorner, -1);
            for (int i = 0; i < faces.Length; i++)
            {
                nextCorner[i] = firstCorner[faces[i]];
                firstCorner[faces[i]] = i;
            }

            root = new GameObject("Continuous ice");
            root.transform.SetParent(planet.transform, false);
            mesh = new Mesh { name = "Ice shell", indexFormat = IndexFormat.UInt32 };
            mesh.MarkDynamic();
            mesh.SetVertexBufferParams(count,
                new VertexAttributeDescriptor(VertexAttribute.Position),
                new VertexAttributeDescriptor(VertexAttribute.Normal),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 1));
            mesh.SetVertexBufferData(vertices, 0, 0, count);
            mesh.SetTriangles(indices, 0);
            root.AddComponent<MeshFilter>().sharedMesh = mesh;
            material = new Material(Resources.Load<Shader>("IceShell"));
            material.SetFloat("_Latitude", limit);
            var renderer = root.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            ClearBrush();
        }

        private static int Row(float y) => Mathf.Clamp((int)((y + 1f) * (Rows / 2)), 0, Rows - 1);
        private static int Column(Vector3 d) => Mathf.FloorToInt(Mathf.Atan2(d.z, d.x) * (Columns / Turn));

        public void SetVisible(bool visible)
        {
            ClearBrush();
            root.SetActive(visible);
        }

        public void ClearBrush()
        {
            previous = default;
            material.SetVector(BrushId, Vector4.zero);
        }

        public void Brush(Vector3 direction, float radiusUpgrade, float amount, int reward)
        {
            float radius = Mathf.Lerp(SmallRadius, LargeRadius, radiusUpgrade);
            material.SetVector(BrushId, new Vector4(direction.x, direction.y, direction.z, radius));
            material.SetFloat(ActiveId, amount > 0 ? 1f : 0f);
            // Hover only needs the shader's radius preview.
            if (amount <= 0f || Mathf.Abs(direction.y) > limit)
            {
                previous = default;
                return;
            }

            // Integrate fast strokes between frames. Never bridge a jump across the globe.
            int steps = 1;
            float distance = (direction - previous).magnitude;
            if (distance < radius * 6f)
                steps = Mathf.Clamp(Mathf.CeilToInt(distance / (radius * 0.5f)), 1, 12);
            float removed = 0;
            for (int i = 1; i <= steps; i++)
            {
                var center = i == steps ? direction : Vector3.Lerp(previous, direction, (float)i / steps).normalized;
                Stamp(center, radius, amount / steps, ref removed);
            }
            previous = direction;

            // Award only newly melted volume, weighted by area, never hits or vertex count.
            if (removed > 0f)
            {
                meltedArea += removed;
                planet.SetEquatorMelt(MeltFraction);
            }
            credit += removed * reward / (Mathf.PI * SmallRadius * SmallRadius * 0.60f);
            int whole = Mathf.FloorToInt(credit);
            if (whole > 0)
            {
                credit -= whole;
                planet.Currency.Add(whole);
            }
        }

        private void Stamp(Vector3 center, float radius, float amount, ref float removed)
        {
            int minRow = Row(center.y - radius), maxRow = Row(center.y + radius);
            int column = Column(center);
            float horizontal = Mathf.Sqrt(Mathf.Max(0, 1 - center.y * center.y));
            int span = horizontal <= radius ? Columns / 2 :
                Mathf.CeilToInt(Mathf.Asin(radius / horizontal) * (Columns / Turn));
            int width = Mathf.Min(Columns, span * 2 + 1);
            float radius2 = radius * radius;
            for (int row = minRow; row <= maxRow; row++)
            for (int x = 0; x < width; x++)
            {
                int bin = row * Columns + ((column - span + x) & (Columns - 1));
                int end = offsets[bin + 1];
                int first = end, last = -1;
                for (int i = offsets[bin]; i < end; i++)
                {
                    ref var sample = ref samples[i];
                    float d2 = (sample.direction - center).sqrMagnitude;
                    if (d2 >= radius2 || Mathf.Abs(sample.direction.y) > limit) continue;
                    ref var v = ref vertices[i];
                    // Keep a little depth below the floor. The shoreline then cuts
                    // through triangle interiors instead of snapping to their edges.
                    const float maxDepth = 1.6f;
                    if (v.depth < maxDepth)
                    {
                        float weight = 1f - Mathf.SmoothStep(0f, 1f, (d2 / radius2 - 0.28f) / 0.72f);
                        float delta = Mathf.Min(maxDepth - v.depth, weight * amount);
                        removed += Mathf.Min(delta, Mathf.Max(0f, 1f - v.depth)) * sample.area;
                        v.depth += delta;
                        v.position = sample.direction * (sample.radius - thickness * v.depth);
                        UpdateHoles(i, v.depth - delta);
                        first = Mathf.Min(first, i);
                        last = i;
                    }
                }
                if (last >= first)
                    mesh.SetVertexBufferData(vertices, first, first, last - first + 1, 0,
                        MeshUpdateFlags.DontRecalculateBounds);
            }
        }

        private void UpdateHoles(int vertex, float previousDepth)
        {
            for (int i = firstCorner[vertex]; i >= 0; i = nextCorner[i])
            {
                int start = i - i % 3;
                ref var a = ref vertices[faces[start]];
                ref var b = ref vertices[faces[start+1]];
                ref var c = ref vertices[faces[start+2]];
                if (a.depth < 0.9999f && b.depth < 0.9999f && c.depth < 0.9999f) continue;
                if (previousDepth >= 1 && a.depth >= 1 && b.depth >= 1 && c.depth >= 1) continue;
                map.Raster(layer, a.position, b.position, c.position, new Vector3(a.depth,b.depth,c.depth));
            }
        }

        public void Dispose()
        {
            Object.Destroy(root);
            Object.Destroy(mesh);
            Object.Destroy(material);
        }
    }
}
