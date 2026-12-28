using System;
using System.Collections.Generic;
using UnityEngine;
using TileDescriptor = LittlePlanet.PlanetSystem.TileTopologyBuilder.TileDescriptor;

namespace LittlePlanet.PlanetSystem
{
    // Tile indices are part of the map format and the ice snapshot format.
    public sealed class PlanetLayout : ScriptableObject
    {
        public const int Subdivisions = 4;
        public const float DefaultRadius = 120f;
        public static readonly int[] TrialRadii = { 60, 90, 105, 120, 150 };
        public static float Radius => Active.MapRadius;
        [NonSerialized] float trialRadius;
        public bool IsTrial => trialRadius > 0;
        public float MapRadius => IsTrial ? trialRadius : DefaultRadius;
        public float MapDatum => MapRadius + TileElevation;
        public const float Latitude = 15f;
        public const float TileElevation = .02f;
        public static float Datum => Active.MapDatum;
        public const float MinHeight = -1.5f;
        public const float MaxHeight = 16f;

        [SerializeField, HideInInspector] float[] heights;
        [SerializeField, HideInInspector] float waterRadius = DefaultRadius + TileElevation;
        [SerializeField, HideInInspector] int landing;
        public int Landing => landing;
        public float Height(int tile) => heights[tile];
        public float WaterRadius => waterRadius;
        public float GroundRadius(int tile) => MapDatum + heights[tile];
        public bool Wet(int tile) => GroundRadius(tile) < waterRadius;

        // Corners are averages, so the lowest point is always a tile centre.
        public bool HasWater
        {
            get
            {
                for (int i = 0; i < heights.Length; i++)
                    if (Wet(i)) return true;
                return false;
            }
        }

        // All presets share the same height samples and shoreline relative to the
        // terrain. The authored layout and its legacy revision stay untouched.
        public PlanetLayout CopyAtRadius(float newRadius)
        {
            if (!(newRadius > 0) || !float.IsFinite(newRadius))
                throw new ArgumentOutOfRangeException(nameof(newRadius));
            var copy = Instantiate(this);
            copy.hideFlags = HideFlags.HideAndDontSave;
            copy.trialRadius = newRadius;
            copy.waterRadius = waterRadius + (newRadius - MapRadius);
            return copy;
        }

        static PlanetLayout active;
        public static PlanetLayout Active
        {
            get
            {
                if (active) return active;
                var layout = Resources.Load<PlanetLayout>("PlanetLayout");
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (layout && Application.isPlaying)
                {
                    var args = Environment.GetCommandLineArgs();
                    int index = Array.IndexOf(args, "-planet-trial");
                    if (index >= 0 && !WorldSave.Preview)
                    {
                        if (index + 1 >= args.Length || !int.TryParse(args[index + 1], out int metres) ||
                            Array.IndexOf(TrialRadii, metres) < 0)
                            throw new ArgumentException("Unsupported -planet-trial radius");
                        layout = layout.CopyAtRadius(metres);
                        Debug.Log($"[LittlePlanet] Radius trial {metres} m | map {layout.Revision}");
                    }
                }
#endif
                if (!layout) throw new InvalidOperationException("Missing Resources/PlanetLayout.asset");
                active = layout;
                return active;
            }
        }

        // Guests must have the same terrain before applying the host's ice blocks.
        public string Revision
        {
            get
            {
                var hash = Hash128.Compute(heights);
                hash.Append(waterRadius);
                hash.Append(landing);
                // Isolate even the 120 m control from regular saves and Steam rooms.
                if (IsTrial) hash.Append(trialRadius);
                return hash.ToString();
            }
        }

        public static List<TileDescriptor> Grid() => Grid(Radius);

        public static List<TileDescriptor> Grid(float radius)
        {
            var sphere = IcosphereBuilder.Build(Subdivisions, radius);
            return TileTopologyBuilder.Build(sphere.Vertices, sphere.Triangles, radius);
        }

        // All three tiles meeting at a corner use exactly the same elevation.
        public Dictionary<Vector3, float> BuildHeights(List<TileDescriptor> grid)
        {
            if (heights == null || heights.Length != grid.Count ||
                landing < 0 || landing >= grid.Count)
                throw new InvalidOperationException("Invalid PlanetLayout data or incompatible tile grid");

            var sums = new Dictionary<Vector3, float>(grid.Count * 2);
            var result = new Dictionary<Vector3, float>(grid.Count * 3);
            foreach (var tile in grid)
            {
                float h = Height(tile.Index);
                result.Add(tile.Center.normalized, h);
                foreach (var corner in tile.Corners)
                {
                    sums.TryGetValue(corner, out var value);
                    sums[corner] = value + h;
                }
            }
            foreach (var pair in sums)
                result.Add(pair.Key.normalized, pair.Value / 3f);
            return result;
        }

#if UNITY_EDITOR
        public void SetHeight(int index, float value) => heights[index] = Mathf.Clamp(value, MinHeight, MaxHeight);
        public void SetWaterRadius(float value) =>
            waterRadius = Mathf.Clamp(value, MapDatum + MinHeight, MapDatum + MaxHeight);
        public void SetLanding(int index) => landing = index;
#endif
    }
}
