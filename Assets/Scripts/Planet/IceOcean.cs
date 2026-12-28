using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace LittlePlanet.PlanetSystem
{
    // One water surface shared by both ice modes. Its triangles follow the same
    // directions as the seabed, so even a small hole can expose a real shoreline.
    internal sealed class IceOcean : IDisposable
    {
        // Global fraction of the initial ice volume, shared by every crew size.
        // Keep this independent of who joins the lobby or leaves mid-shift.
        internal const float UnlockFraction = .0018f;
        internal static readonly string UnlockPercent =
            (UnlockFraction*100).ToString("0.####",System.Globalization.CultureInfo.InvariantCulture).Replace('.',',');
        private readonly Transform water;
        private readonly MeshFilter filter;
        private readonly MeshRenderer renderer;
        private readonly Collider collider;
        private readonly Mesh mesh, originalMesh;
        private readonly Material material, originalMaterial;
        private readonly Vector3 originalScale;
        private readonly bool originalColliderEnabled, originalVisible, onSurface;
        private readonly float lowWater;
        private static readonly int SeaLevel = Shader.PropertyToID("_SeaLevel");

        public float HighWater { get; }
        public Vector3? FirstBasin { get; }

        public IceOcean(Transform water, List<Vector3> terrain, List<int> triangles,
            IReadOnlyList<Tile> tiles, float latitude, float coverage, float rise, bool onSurface, float? designedSeaLevel = null)
        {
            this.water = water;
            this.onSurface = onSurface;
            filter = water.GetComponent<MeshFilter>();
            renderer = water.GetComponent<MeshRenderer>();
            collider = water.GetComponent<Collider>();
            originalMesh = filter.sharedMesh;
            originalMaterial = renderer.sharedMaterial;
            originalVisible = renderer.enabled;
            originalScale = water.localScale;
            originalColliderEnabled = collider != null && collider.enabled;

            if (designedSeaLevel.HasValue)
            {
                lowWater = designedSeaLevel.Value;
            }
            else
            {
                // Sample tile centers once to keep the starting mix of land and water
                // comparable across different random relief seeds.
                float limit = Mathf.Sin(latitude * Mathf.Deg2Rad);
                var basins = new List<Vector3>();
                int offset = 0;
                foreach (var tile in tiles)
                {
                    if (Mathf.Abs(tile.Center.normalized.y) <= limit) basins.Add(terrain[offset]);
                    offset += 1 + tile.Corners.Count;
                }
                if (basins.Count == 0) basins.AddRange(terrain);
                basins.Sort((a, b) => a.sqrMagnitude.CompareTo(b.sqrMagnitude));
                lowWater = basins[Mathf.RoundToInt((basins.Count - 1) * coverage)].magnitude;
                FirstBasin = onSurface
                    ? PreparePools(terrain,basins,limit,Mathf.Max(1,Mathf.RoundToInt(basins.Count*coverage)))
                    : OrbitalInlet(terrain,triangles,basins,limit);
            }
            HighWater = lowWater + rise;

            var points = new Vector3[terrain.Count];
            var uv = new Vector2[terrain.Count];
            for (int i = 0; i < terrain.Count; i++)
            {
                points[i] = terrain[i].normalized * 0.5f;
                uv[i] = new Vector2(terrain[i].magnitude, 0);
            }
            mesh = new Mesh { name = "Subglacial ocean" };
            if (points.Length > 65535) mesh.indexFormat = IndexFormat.UInt32;
            mesh.vertices = points;
            mesh.uv = uv;
            mesh.SetTriangles(triangles, 0);
            material = new Material(Resources.Load<Shader>("IceOcean"));
            filter.sharedMesh = mesh;
            renderer.sharedMaterial = material;
            if (collider != null) collider.enabled = false;
        }

        // Only isolated depressions start below sea level. The bed stays fixed
        // across shifts and all systems (ice, scanner, rendering) share its vertices.
        private Vector3 PreparePools(List<Vector3> terrain,List<Vector3> basins,float limit,int target)
        {
            const float separation=25, depth=.065f, bank=.19f;
            var pools=new List<Vector3>();
            foreach (var p in basins)
            {
                if (pools.Count>=target) break;
                if (Mathf.Abs(p.normalized.y)>limit*.9f) continue;
                bool close=false;
                foreach (var other in pools)
                    if ((other-p).sqrMagnitude<separation*separation) { close=true; break; }
                if (!close) pools.Add(p);
            }
            if (pools.Count==0) pools.Add(basins[0]);
            var first=pools[0];
            foreach (var p in pools) if (Mathf.Abs(p.y)<Mathf.Abs(first.y)) first=p;
            var centres=new HashSet<Vector3>(pools);
            for (int i=0;i<terrain.Count;i++)
            {
                var p=terrain[i];
                if (centres.Contains(p)) terrain[i]=p.normalized*(lowWater-depth);
                else if (p.magnitude<lowWater+bank) terrain[i]=p.normalized*(lowWater+bank);
            }
            // One deposit is reachable by the starter scanner, away from the landing site.
            return Quaternion.AngleAxis(-9f/lowWater*Mathf.Rad2Deg,Vector3.up)*first.normalized;
        }

        private Vector3? OrbitalInlet(List<Vector3> terrain,List<int> triangles,List<Vector3> basins,float limit)
        {
            Vector3? inlet=null;
            // Start looking at ice above a shallow inlet, close to the equator.
            float best = float.PositiveInfinity;
            foreach (var p in basins)
            {
                float depth = lowWater - p.magnitude;
                if (depth <= 0.02f) continue;
                float score = Mathf.Abs(depth - 0.35f) + Mathf.Abs(p.y) * 0.4f;
                if (score >= best) continue;
                best = score;
                inlet = p.normalized;
            }

            // Start the orbital brush over the inlet.
            best = float.PositiveInfinity;
            for (int i = 0; i < triangles.Count; i++)
            {
                var a = terrain[triangles[i]];
                var b = terrain[triangles[i % 3 == 2 ? i-2 : i+1]];
                if (a.magnitude >= lowWater || b.magnitude <= lowWater) continue;
                var shore = Vector3.Lerp(a,b,(lowWater-a.magnitude)/(b.magnitude-a.magnitude)).normalized;
                if (Mathf.Abs(shore.y) >= limit * 0.6f) continue;
                float score = Mathf.Abs(shore.y) - Mathf.Min(0.5f, b.magnitude-a.magnitude)*0.02f;
                if (score >= best) continue;
                best = score;
                inlet = Vector3.MoveTowards(shore,a.normalized,0.002f).normalized;
            }
            return inlet;
        }

        public float SetMelt(float fraction, bool visible)
        {
            if (renderer.enabled != visible) renderer.enabled = visible;
            if (!visible) return 0;
            float radius = Mathf.Lerp(lowWater, HighWater, onSurface ? fraction : Mathf.Sqrt(Mathf.Clamp01(fraction)));
            water.localScale = Vector3.one * (radius * 2f);
            material.SetFloat(SeaLevel, radius);
            return radius;
        }

        public void Dispose()
        {
            if (filter != null) filter.sharedMesh = originalMesh;
            if (renderer != null)
            {
                renderer.sharedMaterial = originalMaterial;
                renderer.enabled = originalVisible;
            }
            if (water != null) water.localScale = originalScale;
            if (collider != null) collider.enabled = originalColliderEnabled;
            Object.Destroy(mesh);
            Object.Destroy(material);
        }
    }
}
