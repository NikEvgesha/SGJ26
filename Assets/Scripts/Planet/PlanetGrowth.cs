using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using static LittlePlanet.PlanetSystem.GrowthMap;

namespace LittlePlanet.PlanetSystem
{
    internal enum SurfaceTool { Melt, Moss, Grass }

    internal sealed class PlanetGrowth : IDisposable
    {
        private const int Size = 32;
        private const int Radius = 14;
        private readonly Planet planet;
        private readonly Material material;
        private readonly Mesh mesh;
        private readonly MeshCollider picker;
        private readonly Texture2D mask, stamp;
        private readonly ushort[] pixels = new ushort[Size * Size];
        private readonly Layer[] layers = new Layer[2];
        private readonly float range;
        private readonly List<Vector3> banks = new();
        private Vector3 bankCenter;
        private float lastWater;
        private Layer layer;
        private string hint;
        private double stroke;
        public GrowthMap Map { get; }
        private static readonly int Cursor = Shader.PropertyToID("_Cursor");

        public PlanetGrowth(Planet planet, Mesh ground, List<int> indices, float latitude, float range)
        {
            this.planet = planet;
            this.range = range;
            var vertices = ground.vertices;
            Map = new GrowthMap(vertices, indices, latitude);
            mask = new Texture2D(Width, Map.Height, TextureFormat.RG16, false, true)
                { name = "Moss and grass", wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp };
            stamp = new Texture2D(Size, Size, TextureFormat.RG16, false, true);
            material = new Material(Resources.Load<Shader>("PlanetGrowth"));
            material.SetTexture("_Growth", mask);
            material.SetFloat("_Band", Scale / Map.Height);
            // The picking collider for melting stays at the ice surface. Aim the
            // planting brush at the actual floor, even at oblique camera angles.
            var root = new GameObject("Shore vegetation") { layer = LayerMask.NameToLayer("Ignore Raycast") };
            root.transform.SetParent(planet.transform, false);
            mesh = new Mesh { name = "Vegetation surface", indexFormat = ground.indexFormat, vertices = vertices };
            mesh.SetTriangles(indices, 0);
            root.AddComponent<MeshFilter>().sharedMesh = mesh;
            picker = root.AddComponent<MeshCollider>();
            picker.sharedMesh = mesh;
            var renderer = root.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        public Layer Select(bool continuous)
        {
            layer = layers[continuous ? 1 : 0] ??= new Layer(Map.Bed.Length);
            mask.SetPixelData(layer.coverage, 0);
            mask.Apply(false);
            Clear();
            return layer;
        }

        public void Clear()
        {
            stroke = 0;
            bankCenter = default;
            material.SetVector(Cursor, Vector4.zero);
            SetHint(null);
        }

        private void SetHint(string text)
        {
            if (hint == text) return;
            hint = text;
            planet.SetBrushHint(text);
        }

        private bool Wet(int index) => layer.open[index] && Map.Bed[index] > 0 && Map.Bed[index] <= lastWater;

        // Only boundary water samples can be the closest ones to dry soil.
        // Reuse the local list until the brush moves or the ocean rises.
        private void FindBanks(Vector3 d, int x, int y)
        {
            if ((bankCenter-d).sqrMagnitude < 0.0001f && planet.CurrentWaterRadius == lastWater) return;
            lastWater = planet.CurrentWaterRadius;
            bankCenter = d;
            banks.Clear();
            int reach = Mathf.CeilToInt(range * Scale) + Size;
            int span = Mathf.CeilToInt(reach / Mathf.Max(0.1f, Mathf.Sqrt(1 - d.y*d.y)));
            for (int j = Mathf.Max(1, y-reach); j <= Mathf.Min(Map.Height-2, y+reach); j++)
            for (int i = x-span; i <= x+span; i++)
            {
                int k = Index(i,j);
                if (Wet(k) && !(Wet(k-Width) && Wet(k+Width) && Wet(Index(i-1,j)) && Wet(Index(i+1,j))))
                    banks.Add(Map.Direction(i,j));
            }
        }

        private bool Damp(Vector3 d)
        {
            foreach (var water in banks)
                if ((d-water).sqrMagnitude <= range*range) return true;
            return false;
        }

        public void Aim(Ray ray, SurfaceTool tool, float seconds)
        {
            if (!picker.Raycast(ray, out var hit, Mathf.Infinity))
            {
                Clear();
                return;
            }
            Paint(planet.transform.InverseTransformPoint(hit.point).normalized, tool, seconds);
        }

        public void Paint(Vector3 d, SurfaceTool tool, float seconds)
        {
            int x = Column(d), y = Map.Row(d);
            bool moss = tool == SurfaceTool.Moss;
            int id = Index(x,y);
            string reason = null;
            if (y < 0 || y >= Map.Height || !layer.open[id]) reason = "Сначала растопи лёд";
            else if (Map.Bed[id] <= planet.CurrentWaterRadius) reason = "Нужна суша";
            else if (moss)
            {
                FindBanks(d,x,y);
                if (!Damp(Map.Direction(x,y))) reason = "Нужна открытая вода рядом";
            }
            else if ((layer.coverage[id] & 255) < 255) reason = "Сначала вырасти мох";

            material.SetVector(Cursor, new Vector4(d.x, d.y, d.z, (reason == null ? Radius : -Radius) / Scale));
            if (reason != null)
            {
                stroke = 0;
                SetHint(reason);
                return;
            }
            if (seconds > 0) Grow(d,x,y,moss,seconds);
            else stroke = 0;
            if (layer.coverage[id] == 65535) SetHint("Трава выросла");
            else if (moss && (layer.coverage[id] & 255) == 255) SetHint("Мох вырос. 3 — трава");
            else SetHint(moss ? "Зажми ЛКМ у воды" : "Зажми ЛКМ на мху");
        }

        private void Grow(Vector3 d, int x, int y, bool moss, float seconds)
        {
            // Quantize accumulated time, not each frame. Thin edges keep growing
            // even when a single frame contributes less than one mask level.
            double previous = stroke;
            stroke += 255.0 * seconds / (moss ? 0.72 : 0.95);
            bool dirty = false;
            int left = (x - Size/2) & (Width-1);
            int bottom = Mathf.Clamp(y - Size/2, 0, Map.Height - Size);
            for (int j = 0; j < Size; j++)
            for (int i = 0; i < Size; i++)
            {
                int k = Index(left+i, bottom+j);
                ushort old = layer.coverage[k];
                if (!layer.open[k] || Map.Bed[k] <= planet.CurrentWaterRadius) continue;
                var point = Map.Direction(left+i,bottom+j);
                float r2 = (d-point).sqrMagnitude * (Scale*Scale / (Radius*Radius));
                if (r2 >= 1) continue;
                int value = moss ? old & 255 : old >> 8;
                if (value == 255 || (moss ? !Damp(point) : (old & 255) != 255)) continue;
                float weight = 1 - Mathf.SmoothStep(0, 1, (r2 - 0.42f) / 0.58f);
                int growth = (int)(stroke * weight) - (int)(previous * weight);
                if (growth <= 0) continue;
                int next = Mathf.Min(255, value + growth);
                layer.coverage[k] = (ushort)(moss ? next : (next << 8) | 255);
                dirty = true;
            }
            if (dirty) Upload(left, bottom);
        }

        private void Upload(int left, int bottom)
        {
            // Upload 2 KiB per stroke instead of resending the equatorial belt.
            int first = Mathf.Min(Size, Width - left);
            for (int j = 0; j < Size; j++)
            {
                Array.Copy(layer.coverage, Index(left,bottom+j), pixels, j*Size, first);
                if (first < Size)
                    Array.Copy(layer.coverage, Index(0,bottom+j), pixels, j*Size+first, Size-first);
            }
            stamp.SetPixelData(pixels, 0);
            stamp.Apply(false);
            Graphics.CopyTexture(stamp,0,0,0,0,first,Size, mask,0,0,left,bottom);
            if (first < Size)
                Graphics.CopyTexture(stamp,0,0,first,0,Size-first,Size, mask,0,0,0,bottom);
        }

        public void Dispose()
        {
            if (picker != null) Object.Destroy(picker.gameObject);
            Object.Destroy(mesh);
            Object.Destroy(mask);
            Object.Destroy(stamp);
            Object.Destroy(material);
        }
    }
}
