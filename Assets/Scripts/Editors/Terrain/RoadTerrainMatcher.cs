// RoadTerrainMatcher.cs
// Location: Assets/Scripts/Editors/Terrain/RoadTerrainMatcher.cs
//
// The maths behind the Road Terrain Match window. It knows nothing about the
// window, Undo or the Terrain component: triangles and heights go in, new
// heights come out (Single Responsibility).
//
// How it works:
//   1. STAMP  - for each road triangle, find the terrain points under it and
//               work out the exact road height at each one. The shoulder is
//               stamped too, level with the closest road edge.
//   2. SPREAD - give every nearby point its closest stamped road point.
//   3. BLEND  - ease from road height back to the original land.
//   4. SMOOTH - soften only the slopes; the road points stay locked.

#if UNITY_EDITOR   // keeps this tool out of game builds, whatever folder it's in
using UnityEngine;

namespace RelaxingDrive.EditorTools
{
    /// <summary>A rectangle of terrain points. All heights are world Y, in metres.</summary>
    public class HeightGrid
    {
        public int Width, Depth;          // number of points along X and Z
        public float OriginX, OriginZ;    // world position of point (0,0)
        public float SpacingX, SpacingZ;  // metres between points
        public float[] Heights;           // index = z * Width + x
    }

    public struct RoadMatchSettings
    {
        public float Clearance;     // metres the terrain sits below the road
        public float ShoulderWidth; // metres of level ground beside the road
        public float SlopeWidth;    // metres to blend back to the original land, after the shoulder
        public int SmoothingPasses;
    }

    public class RoadMatchResult
    {
        public float[] NewHeights;
        public int RoadPoints;      // points under the road and its shoulder
        public float MinRoadHeight = float.MaxValue;
        public float MaxRoadHeight = float.MinValue;
        public float LargestRaise;
        public float LargestCut;
    }

    public static class RoadTerrainMatcher
    {
        // Heights this close (metres) count as a tie; the higher one wins.
        private const float TieDistance = 0.001f;

        /// <summary>
        /// How far past the road edge the land really stays at road height. It must
        /// cover more than one grid diagonal, or the slope starts under the road edge
        /// and pokes through. So a very small shoulder is widened to that minimum.
        /// </summary>
        public static float GetShoulderWidth(HeightGrid grid, float requestedWidth)
        {
            float minimum = 1.5f * Mathf.Max(grid.SpacingX, grid.SpacingZ);
            return Mathf.Max(minimum, requestedWidth);
        }

        /// <param name="vertices">Road vertices in WORLD space.</param>
        /// <param name="triangles">Three vertex indices per triangle.</param>
        public static RoadMatchResult Match(HeightGrid grid, Vector3[] vertices, int[] triangles, RoadMatchSettings settings)
        {
            int count = grid.Width * grid.Depth;
            float[] roadHeight = new float[count];
            float[] roadDistance = new float[count];
            int[] nearest = new int[count];   // index of the closest road point, -1 = none yet

            for (int i = 0; i < count; i++)
            {
                roadDistance[i] = float.MaxValue;
                nearest[i] = -1;
            }

            StampRoad(grid, vertices, triangles, GetShoulderWidth(grid, settings.ShoulderWidth), roadHeight, roadDistance);

            RoadMatchResult result = new RoadMatchResult { NewHeights = (float[])grid.Heights.Clone() };
            for (int i = 0; i < count; i++)
            {
                if (roadDistance[i] == float.MaxValue) continue;

                nearest[i] = i;
                result.RoadPoints++;
                result.MinRoadHeight = Mathf.Min(result.MinRoadHeight, roadHeight[i]);
                result.MaxRoadHeight = Mathf.Max(result.MaxRoadHeight, roadHeight[i]);
            }

            if (result.RoadPoints == 0) return result;

            SpreadNearest(grid, nearest);
            bool[] isSlope = BlendToLand(grid, roadHeight, nearest, settings, result.NewHeights);
            SmoothSlopes(grid, isSlope, settings.SmoothingPasses, result.NewHeights);

            for (int i = 0; i < count; i++)
            {
                float change = result.NewHeights[i] - grid.Heights[i];
                result.LargestRaise = Mathf.Max(result.LargestRaise, change);
                result.LargestCut = Mathf.Max(result.LargestCut, -change);
            }

            return result;
        }

        // ---------- 1. STAMP ----------

        private static void StampRoad(HeightGrid grid, Vector3[] vertices, int[] triangles, float margin, float[] roadHeight, float[] roadDistance)
        {
            for (int t = 0; t + 2 < triangles.Length; t += 3)
            {
                Vector3 a = vertices[triangles[t]];
                Vector3 b = vertices[triangles[t + 1]];
                Vector3 c = vertices[triangles[t + 2]];

                // Only visit terrain points near this triangle. This is why the tool
                // is quick: the old script checked every vertex for every point.
                int minX = Mathf.Max(0, Mathf.CeilToInt((Mathf.Min(a.x, Mathf.Min(b.x, c.x)) - margin - grid.OriginX) / grid.SpacingX));
                int maxX = Mathf.Min(grid.Width - 1, Mathf.FloorToInt((Mathf.Max(a.x, Mathf.Max(b.x, c.x)) + margin - grid.OriginX) / grid.SpacingX));
                int minZ = Mathf.Max(0, Mathf.CeilToInt((Mathf.Min(a.z, Mathf.Min(b.z, c.z)) - margin - grid.OriginZ) / grid.SpacingZ));
                int maxZ = Mathf.Min(grid.Depth - 1, Mathf.FloorToInt((Mathf.Max(a.z, Mathf.Max(b.z, c.z)) + margin - grid.OriginZ) / grid.SpacingZ));

                for (int z = minZ; z <= maxZ; z++)
                {
                    for (int x = minX; x <= maxX; x++)
                    {
                        float px = grid.OriginX + x * grid.SpacingX;
                        float pz = grid.OriginZ + z * grid.SpacingZ;

                        SampleTriangle(px, pz, a, b, c, out float distance, out float height);
                        if (distance > margin) continue;

                        int i = z * grid.Width + x;
                        bool closer = distance < roadDistance[i] - TieDistance;
                        bool tieButHigher = Mathf.Abs(distance - roadDistance[i]) <= TieDistance && height > roadHeight[i];

                        // "Higher wins" follows the driving surface, not an underside.
                        if (closer || tieButHigher)
                        {
                            roadDistance[i] = distance;
                            roadHeight[i] = height;
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Looking straight down: how far is the point from the triangle, and how
        /// high is the triangle there? Distance is 0 when the point is inside.
        /// </summary>
        private static void SampleTriangle(float px, float pz, Vector3 a, Vector3 b, Vector3 c, out float distance, out float height)
        {
            // Barycentric weights: how much each corner contributes at this point.
            float area = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
            if (Mathf.Abs(area) > 1e-6f)   // about 0 = vertical wall, seen edge-on
            {
                float wa = ((b.z - c.z) * (px - c.x) + (c.x - b.x) * (pz - c.z)) / area;
                float wb = ((c.z - a.z) * (px - c.x) + (a.x - c.x) * (pz - c.z)) / area;
                float wc = 1f - wa - wb;

                if (wa >= 0f && wb >= 0f && wc >= 0f)
                {
                    distance = 0f;
                    height = wa * a.y + wb * b.y + wc * c.y;
                    return;
                }
            }

            // Outside: use the closest point on the three edges.
            distance = float.MaxValue;
            height = float.MinValue;
            SampleEdge(px, pz, a, b, ref distance, ref height);
            SampleEdge(px, pz, b, c, ref distance, ref height);
            SampleEdge(px, pz, c, a, ref distance, ref height);
        }

        private static void SampleEdge(float px, float pz, Vector3 a, Vector3 b, ref float distance, ref float height)
        {
            float dx = b.x - a.x, dz = b.z - a.z;
            float lengthSquared = dx * dx + dz * dz;
            float t = lengthSquared > 1e-8f
                ? Mathf.Clamp01(((px - a.x) * dx + (pz - a.z) * dz) / lengthSquared)
                : (a.y > b.y ? 0f : 1f);   // vertical edge: take its top

            float ox = px - (a.x + dx * t), oz = pz - (a.z + dz * t);
            float d = Mathf.Sqrt(ox * ox + oz * oz);
            float h = a.y + (b.y - a.y) * t;

            if (d < distance - TieDistance || (Mathf.Abs(d - distance) <= TieDistance && h > height))
            {
                distance = d;
                height = h;
            }
        }

        // ---------- 2. SPREAD ----------

        /// <summary>
        /// Each point asks its neighbours "who is your closest road point?" and keeps
        /// the best answer. One sweep down and one sweep up reaches the whole grid.
        /// </summary>
        private static void SpreadNearest(HeightGrid grid, int[] nearest)
        {
            int w = grid.Width, d = grid.Depth;

            for (int z = 0; z < d; z++)
            {
                for (int x = 0; x < w; x++)
                {
                    Ask(grid, nearest, x, z, -1, 0);
                    Ask(grid, nearest, x, z, 0, -1);
                    Ask(grid, nearest, x, z, -1, -1);
                    Ask(grid, nearest, x, z, 1, -1);
                }
                for (int x = w - 1; x >= 0; x--) Ask(grid, nearest, x, z, 1, 0);
            }

            for (int z = d - 1; z >= 0; z--)
            {
                for (int x = w - 1; x >= 0; x--)
                {
                    Ask(grid, nearest, x, z, 1, 0);
                    Ask(grid, nearest, x, z, 0, 1);
                    Ask(grid, nearest, x, z, 1, 1);
                    Ask(grid, nearest, x, z, -1, 1);
                }
                for (int x = 0; x < w; x++) Ask(grid, nearest, x, z, -1, 0);
            }
        }

        private static void Ask(HeightGrid grid, int[] nearest, int x, int z, int stepX, int stepZ)
        {
            int nx = x + stepX, nz = z + stepZ;
            if (nx < 0 || nz < 0 || nx >= grid.Width || nz >= grid.Depth) return;

            int candidate = nearest[nz * grid.Width + nx];
            if (candidate < 0) return;

            int i = z * grid.Width + x;
            if (nearest[i] < 0 || DistanceTo(grid, x, z, candidate) < DistanceTo(grid, x, z, nearest[i]))
                nearest[i] = candidate;
        }

        private static float DistanceTo(HeightGrid grid, int x, int z, int index)
        {
            float dx = (index % grid.Width - x) * grid.SpacingX;
            float dz = (index / grid.Width - z) * grid.SpacingZ;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        // ---------- 3. BLEND ----------

        /// <summary>Writes the new heights and returns which points are slope (not road).</summary>
        private static bool[] BlendToLand(HeightGrid grid, float[] roadHeight, int[] nearest, RoadMatchSettings settings, float[] heights)
        {
            bool[] isSlope = new bool[heights.Length];

            for (int z = 0; z < grid.Depth; z++)
            {
                for (int x = 0; x < grid.Width; x++)
                {
                    int i = z * grid.Width + x;
                    float target = roadHeight[nearest[i]] - settings.Clearance;

                    if (nearest[i] == i)
                    {
                        heights[i] = target;
                        continue;
                    }

                    float distance = DistanceTo(grid, x, z, nearest[i]);
                    if (distance >= settings.SlopeWidth) continue;

                    // SmoothStep starts and ends flat, so there's no crease at either end.
                    float t = Mathf.SmoothStep(0f, 1f, distance / settings.SlopeWidth);
                    heights[i] = Mathf.Lerp(target, grid.Heights[i], t);
                    isSlope[i] = true;
                }
            }

            return isSlope;
        }

        // ---------- 4. SMOOTH ----------

        /// <summary>Averages each slope point with its neighbours. Road points never move.</summary>
        private static void SmoothSlopes(HeightGrid grid, bool[] isSlope, int passes, float[] heights)
        {
            float[] source = new float[heights.Length];

            for (int pass = 0; pass < passes; pass++)
            {
                System.Array.Copy(heights, source, heights.Length);

                for (int z = 1; z < grid.Depth - 1; z++)
                {
                    for (int x = 1; x < grid.Width - 1; x++)
                    {
                        int i = z * grid.Width + x;
                        if (!isSlope[i]) continue;

                        float sum = 0f;
                        for (int oz = -1; oz <= 1; oz++)
                            for (int ox = -1; ox <= 1; ox++)
                                sum += source[i + oz * grid.Width + ox];

                        heights[i] = sum / 9f;
                    }
                }
            }
        }
    }
}
#endif