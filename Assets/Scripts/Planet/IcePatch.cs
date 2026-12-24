using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    // One patch is rented on first contact and returned when the last chip melts.
    internal sealed class IcePatch
    {
        public struct Chip
        {
            public int a, b, c;
            public bool onRim;
            public bool exposed;
            public Vector3 center;
            public float heat;
        }

        public const int Divisions = 3;
        public const int MaxChips = 6 * Divisions * Divisions;
        public const int MaxPoints = 1 + 6 * Divisions * (Divisions + 1) / 2;
        public readonly Vector3[] Points = new Vector3[MaxPoints];
        public readonly float[] Heat = new float[MaxPoints];
        public int PointCount { get; private set; }
        public readonly Chip[] Chips = new Chip[MaxChips];
        public readonly int Slot;
        public int Count { get; private set; }
        public int TileIndex { get; private set; }
        public float Progress { get; private set; }

        private Vector3 normal;
        private float tileRadius;

        public IcePatch(int slot) => Slot = slot;

        public void Split(Tile tile, IceGeometry ice)
        {
            TileIndex = tile.Index;
            normal = tile.Center.normalized;
            Progress = 0;
            Count = 0;
            PointCount = 0;
            var center = ice.Center(tile);
            float totalRadius = 0;
            for (int j = 0; j < tile.Corners.Count; j++)
            {
                var a = ice.Corner(tile, j) - center;
                var b = ice.Corner(tile, (j + 1) % tile.Corners.Count) - center;
                totalRadius += Vector3.ProjectOnPlane(a, normal).magnitude;

                // Subdivide on the original terrain triangle, keeping the shared edges aligned.
                Vector3 Point(int x, int y)
                {
                    var p = center + (a * x + b * y) / Divisions;
                    if (x == 1 && y == 1)
                        p += (a - b) * (0.075f * Mathf.Sin(tile.Index + 3.7f * j));
                    return p;
                }

                for (int x = 0; x < Divisions; x++)
                for (int y = 0; y < Divisions - x; y++)
                {
                    var right = Point(x + 1, y);
                    var upper = Point(x, y + 1);
                    Add(Point(x, y), right, upper, x + y == Divisions - 1);
                    if (x + y < Divisions - 1)
                        Add(right, Point(x + 1, y + 1), upper);
                }
            }

            tileRadius = totalRadius / tile.Corners.Count;
        }

        // Weld only once on first contact. The same point controls every adjoining face.
        private int PointIndex(Vector3 position)
        {
            for (int i = 0; i < PointCount; i++)
            {
                if (Points[i].Equals(position)) return i;
            }
            Points[PointCount] = position;
            Heat[PointCount] = 0;
            return PointCount++;
        }

        private void Add(Vector3 a, Vector3 b, Vector3 c, bool onRim = false)
        {
            Chips[Count++] = new Chip
            {
                a = PointIndex(a), b = PointIndex(b), c = PointIndex(c),
                center = (a + b + c) / 3f, onRim = onRim
            };
        }

        // Select against the original surface so the target doesn't shift as the ice sinks.
        private int FindChip(Vector3 hit)
        {
            int nearest = 0;
            float best = float.PositiveInfinity;
            for (int i = 0; i < Count; i++)
            {
                ref var chip = ref Chips[i];
                Vector3 a = Points[chip.a] - hit, b = Points[chip.b] - hit, c = Points[chip.c] - hit;
                float ab = Vector3.Dot(normal, Vector3.Cross(a, b));
                float bc = Vector3.Dot(normal, Vector3.Cross(b, c));
                float ca = Vector3.Dot(normal, Vector3.Cross(c, a));
                if ((ab >= 0 && bc >= 0 && ca >= 0) || (ab <= 0 && bc <= 0 && ca <= 0)) return i;
                float distance = (chip.center - hit).sqrMagnitude;
                if (distance >= best) continue;
                best = distance;
                nearest = i;
            }
            return nearest;
        }

        public bool Melt(Vector3 hit, float amount, float brushRadius, out int completed)
        {
            completed = 0;
            int target = FindChip(hit);
            float radius = brushRadius * tileRadius;
            float radiusSquared = radius * radius;
            bool changed = false;
            float sum = 0;
            int remaining = 0;
            for (int i = 0; i < Count; i++)
            {
                ref var chip = ref Chips[i];
                float d2 = i == target ? 0f : Vector3.ProjectOnPlane(chip.center - hit, normal).sqrMagnitude;
                if (chip.heat < 1f && (i == target || d2 < radiusSquared))
                {
                    float weight = i == target ? 1f : 1f - 0.62f * d2 / radiusSquared;
                    float heat = Mathf.Min(1f, chip.heat + amount * weight);
                    // A melted face must reach the ground at all three corners.
                    // Only the rendered edge is shared. Each chip keeps its own progress.
                    Heat[chip.a] = Mathf.Max(Heat[chip.a], heat);
                    Heat[chip.b] = Mathf.Max(Heat[chip.b], heat);
                    Heat[chip.c] = Mathf.Max(Heat[chip.c], heat);
                    chip.heat = heat;
                    if (heat >= 1f) completed++;
                    changed = true;
                }
                if (chip.heat < 1f) remaining++;
                sum += chip.heat;
            }
            Progress = remaining == 0 ? 1f : Mathf.Min(0.99999f, sum / Count);
            return changed;
        }
    }
}
