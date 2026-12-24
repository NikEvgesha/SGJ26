using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace LittlePlanet.PlanetSystem
{
    internal sealed class IceGeometry : IDisposable
    {
        private struct Vertex
        {
            public Vector3 position;
            public Vector4 data;

            public Vertex(Vector3 point, int tile, float band, float height, float edge)
            {
                position = point;
                data = new Vector4(tile, band, height, edge);
            }
        }

        private const int SlotsPerPage = 16;
        private const int RimEdges = 6 * IcePatch.Divisions;
        private const int RimStart = IcePatch.MaxPoints + IcePatch.MaxChips * 3;
        private const int SlotVertices = RimStart + RimEdges * 4;
        private const int SlotIndices = IcePatch.MaxChips * 21 + RimEdges * 6;
        private static readonly int Hover = Shader.PropertyToID("_Hover");
        private static readonly int Active = Shader.PropertyToID("_Active");
        private readonly GameObject root;
        private readonly Material material;
        private readonly Mesh caps;
        private readonly float thickness;
        private readonly float wallDepth;
        private readonly int[] offsets;
        private readonly List<Vector3> surface;
        private sealed class Page
        {
            public Mesh mesh;
            public MeshRenderer renderer;
            public int used;
        }

        private readonly List<Page> pages = new();
        private readonly Vertex[] scratch = new Vertex[SlotVertices];
        private int slots;
        private readonly ushort[] indicesScratch = new ushort[SlotIndices];

        public IceGeometry(Planet planet, List<Vector3> surface, float thickness, float latitudeLimit)
        {
            this.surface = surface;
            this.thickness = thickness;
            wallDepth = planet.IceWallDepth;
            root = new GameObject("Ice");
            root.transform.SetParent(planet.transform, false);
            material = new Material(Resources.Load<Shader>("PlanetIce"));
            material.SetFloat("_Snow",planet.OnSurface ? 1f : 0f);
            Highlight(null, false);

            // One shared center plus three concentric rings per intact tile.
            var tiles = planet.Tiles;
            offsets = new int[tiles.Count];
            int corners = surface.Count - tiles.Count;
            var vertices = new Vertex[tiles.Count + corners * 3];
            var indices = new int[corners * 15];
            int src = 0, dst = 0, index = 0;
            foreach (var tile in tiles)
            {
                int id = tile.Index;
                offsets[id] = src;
                int count = tile.Corners.Count;
                float band = Mathf.Abs(tile.Center.normalized.y) <= latitudeLimit ? 1f : 0f;
                var center = surface[src++];
                int top = dst;
                vertices[dst++] = new Vertex(center, id, band, 1, 0);
                for (int j = 0; j < count; j++)
                {
                    var corner = surface[src++];
                    var depth = corner.normalized * thickness;
                    int a = dst, b = top + 1 + 3 * ((j + 1) % count);
                    vertices[dst++] = new Vertex(Vector3.Lerp(center, corner, 0.91f), id, band, 1, 0);
                    vertices[dst++] = new Vertex(corner - depth * 0.12f, id, band, 0.88f, 1);
                    vertices[dst++] = new Vertex(corner - corner.normalized * wallDepth, id, band, 0, 0);
                    Triangle(top, a, b);
                    Triangle(a, a + 1, b + 1);
                    Triangle(a, b + 1, b);
                    Triangle(a + 1, a + 2, b + 2);
                    Triangle(a + 1, b + 2, b + 1);
                }
            }

            void Triangle(int a, int b, int c)
            {
                indices[index++] = a;
                indices[index++] = b;
                indices[index++] = c;
            }

            caps = CreateMesh(root, vertices, indices);
            // A surface camera usually has the planet centre outside its frustum.
            // The immutable cap bounds also enclose every page of melting fragments.
            caps.RecalculateBounds();
        }

        public Vector3 Center(Tile tile) => surface[offsets[tile.Index]];
        public void SetVisible(bool visible) => root.SetActive(visible);
        public Vector3 Corner(Tile tile, int i) => surface[offsets[tile.Index] + 1 + i];

        public void Highlight(Tile tile, bool heating)
        {
            material.SetFloat(Hover, tile?.Index ?? -1);
            material.SetFloat(Active, heating ? tile.Index : -1);
        }

        public void HideCap(Tile tile)
        {
            int start = 3 * offsets[tile.Index] - 2 * tile.Index;
            int length = 1 + tile.Corners.Count * 3;
            Array.Clear(scratch, 0, length);
            caps.SetVertexBufferData(scratch, 0, start, length, 0, MeshUpdateFlags.DontRecalculateBounds);
        }

        // Grow only as the number of partially melted tiles grows. A page is one
        // draw call, not a GameObject or collider for each of its 864 chips.
        public int AllocateSlot()
        {
            if (slots % SlotsPerPage == 0)
            {
                var page = new GameObject("Ice fragments");
                page.transform.SetParent(root.transform, false);
                var mesh = CreateMesh(page, new Vertex[SlotVertices * SlotsPerPage], new int[SlotIndices * SlotsPerPage]);
                mesh.bounds = caps.bounds;
                pages.Add(new Page { mesh = mesh, renderer = page.GetComponent<MeshRenderer>() });
            }
            return slots++;
        }

        public void Upload(IcePatch patch, bool newPatch)
        {
            int id = patch.TileIndex;
            Array.Clear(scratch, 0, scratch.Length);
            int slot = patch.Slot % SlotsPerPage;
            int start = slot * SlotVertices;
            var page = pages[patch.Slot / SlotsPerPage];
            if (patch.Progress < 1f)
            {
                for (int i = 0; i < patch.PointCount; i++)
                {
                    scratch[i] = Surface(patch.Points[i], patch.Heat[i]);
                }

                int rim = RimStart;
                int index = 0;
                for (int i = 0; i < patch.Count; i++)
                {
                    ref var chip = ref patch.Chips[i];
                    // The middle can expose ground even if all adjoining chips are cold.
                    // Slopes meet at shared edges, keeping the sheet continuous.
                    int inner = IcePatch.MaxPoints + i * 3;
                    scratch[inner] = Surface(Vector3.Lerp(chip.center, patch.Points[chip.a], 0.65f), chip.heat);
                    scratch[inner + 1] = Surface(Vector3.Lerp(chip.center, patch.Points[chip.b], 0.65f), chip.heat);
                    scratch[inner + 2] = Surface(Vector3.Lerp(chip.center, patch.Points[chip.c], 0.65f), chip.heat);
                    if (newPatch)
                    {
                        Triangle(inner, inner + 1, inner + 2);
                        Slope(chip.a, chip.b, inner, inner + 1);
                        Slope(chip.b, chip.c, inner + 1, inner + 2);
                        Slope(chip.c, chip.a, inner + 2, inner);
                    }
                    if (!chip.onRim) continue;
                    // Only the outside of the tile needs vertical walls.
                    WriteSide(rim, chip.b);
                    WriteSide(rim + 2, chip.c);
                    if (newPatch)
                    {
                        Triangle(rim, rim + 1, rim + 3);
                        Triangle(rim, rim + 3, rim + 2);
                    }
                    rim += 4;
                }
                if (newPatch)
                {
                    Array.Clear(indicesScratch, index, SlotIndices - index);
                    page.mesh.SetIndexBufferData(indicesScratch, 0, slot * SlotIndices, SlotIndices,
                        MeshUpdateFlags.DontRecalculateBounds);
                }

                Vertex Surface(Vector3 point, float heat)
                {
                    float t = Mathf.SmoothStep(0, 1, heat);
                    var top = point - point.normalized * (thickness * 1.02f * t);
                    // A submerged corner also belongs to the surrounding ice.
                    // Fade its tint out so it cannot leave streaks on cold faces.
                    return new Vertex(top, id, 2 + t, 1, -t * (1f - t));
                }

                void Slope(int a, int b, int innerA, int innerB)
                {
                    Triangle(a, b, innerB);
                    Triangle(a, innerB, innerA);
                }

                void Triangle(int a, int b, int c)
                {
                    indicesScratch[index++] = (ushort)(start + a);
                    indicesScratch[index++] = (ushort)(start + b);
                    indicesScratch[index++] = (ushort)(start + c);
                }

                void WriteSide(int dst, int point)
                {
                    var p = patch.Points[point];
                    var bottom = p - p.normalized * (wallDepth * 1.02f);
                    var top = scratch[point].data.y >= 3f ? bottom : scratch[point].position;
                    scratch[dst] = new Vertex(top, id, 1, 1, scratch[point].data.w);
                    scratch[dst + 1] = new Vertex(bottom, id, 1, 0, 0);
                }
            }
            page.mesh.SetVertexBufferData(scratch, 0, start, SlotVertices,
                0, MeshUpdateFlags.DontRecalculateBounds);
            if (newPatch) page.used++;
            if (patch.Progress >= 1f) page.used--;
            if (newPatch || patch.Progress >= 1f) page.renderer.enabled = page.used > 0;
        }

        private Mesh CreateMesh(GameObject obj, Vertex[] vertices, int[] indices)
        {
            var mesh = new Mesh { name = obj.name };
            mesh.MarkDynamic();
            mesh.SetVertexBufferParams(vertices.Length,
                new VertexAttributeDescriptor(VertexAttribute.Position),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4));
            mesh.SetVertexBufferData(vertices, 0, 0, vertices.Length);
            mesh.SetTriangles(indices, 0);
            obj.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = obj.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return mesh;
        }

        public void Dispose()
        {
            Object.Destroy(root);
            Object.Destroy(caps);
            foreach (var page in pages) Object.Destroy(page.mesh);
            Object.Destroy(material);
        }
    }
}
