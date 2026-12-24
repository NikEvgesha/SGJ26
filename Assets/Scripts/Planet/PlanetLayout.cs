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
        public const float Radius = 120f;
        public const float Latitude = 15f;
        public const float TileElevation = .02f;
        public const float Datum = Radius + TileElevation;
        public const float MinHeight = -1.5f;
        public const float MaxHeight = 16f;

        [SerializeField, HideInInspector] float[] heights;
        [SerializeField, HideInInspector] float waterRadius = Datum;
        [SerializeField, HideInInspector] int landing;
        public int Landing => landing;
        public float Height(int tile) => heights[tile];
        public float WaterRadius => waterRadius;
        public float GroundRadius(int tile) => Datum + heights[tile];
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

        static PlanetLayout active;
        public static PlanetLayout Active
        {
            get
            {
                if (!active) active = Resources.Load<PlanetLayout>("PlanetLayout");
                return active ? active : throw new InvalidOperationException("Missing Resources/PlanetLayout.asset");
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
                return hash.ToString();
            }
        }

        public static List<TileDescriptor> Grid()
        {
            var sphere = IcosphereBuilder.Build(Subdivisions, Radius);
            return TileTopologyBuilder.Build(sphere.Vertices, sphere.Triangles, Radius);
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
            waterRadius = Mathf.Clamp(value, Datum + MinHeight, Datum + MaxHeight);
        public void SetLanding(int index) => landing = index;
#endif
    }
}
