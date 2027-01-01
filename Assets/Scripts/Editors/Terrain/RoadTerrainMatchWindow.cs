// RoadTerrainMatchWindow.cs
// Location: Assets/Scripts/Editors/Terrain/RoadTerrainMatchWindow.cs
//
// Editor window that shapes a terrain to the height of a road mesh.
// Open it from: Tools > Sunday Drive > Match Terrain To Road
//
// "Check" only reports. "Match" changes the terrain (Ctrl+Z undoes it).
// The maths lives in RoadTerrainMatcher.cs; this file handles Unity.
//
// The road mesh does NOT need Read/Write enabled: MeshUtility can read
// it in the editor either way.

#if UNITY_EDITOR   // keeps this tool out of game builds, whatever folder it's in
using Unity.Collections;
using UnityEditor;
using UnityEngine;

namespace RelaxingDrive.EditorTools
{
    public class RoadTerrainMatchWindow : EditorWindow
    {
        [SerializeField] private MeshFilter road;
        [SerializeField] private Terrain terrain;
        [SerializeField] private float clearance = 0.05f;
        [SerializeField] private float shoulderWidth = 3f;
        [SerializeField] private float slopeWidth = 25f;
        [SerializeField] private int smoothingPasses = 4;

        private string report = "Pick the road, then press Check.";
        private MessageType reportType = MessageType.Info;

        // Everything worked out by Check, ready for Match to write.
        private class Plan
        {
            public int StartX, StartZ;
            public HeightGrid Grid;
            public RoadMatchResult Result;
            public int ClampedPoints;
        }

        [MenuItem("Tools/Sunday Drive/Match Terrain To Road")]
        private static void Open()
        {
            GetWindow<RoadTerrainMatchWindow>("Road Terrain Match");
        }

        private void OnGUI()
        {
            road = (MeshFilter)EditorGUILayout.ObjectField(
                new GUIContent("Road", "The road object in the scene"), road, typeof(MeshFilter), true);
            terrain = (Terrain)EditorGUILayout.ObjectField(
                new GUIContent("Terrain", "The terrain to reshape (TerrainLarge)"), terrain, typeof(Terrain), true);

            EditorGUILayout.Space();
            clearance = EditorGUILayout.Slider(
                new GUIContent("Clearance (m)", "How far the terrain sits below the road, to stop flickering"), clearance, 0f, 0.5f);
            shoulderWidth = EditorGUILayout.Slider(
                new GUIContent("Shoulder Width (m)", "Ground kept level with the road edge, on each side, before the slope starts"), shoulderWidth, 0f, 20f);
            slopeWidth = EditorGUILayout.Slider(
                new GUIContent("Slope Width (m)", "Distance after the shoulder over which the land returns to its original height"), slopeWidth, 1f, 150f);
            smoothingPasses = EditorGUILayout.IntSlider(
                new GUIContent("Slope Smoothing", "Softens the slopes only, never the road"), smoothingPasses, 0, 20);

            EditorGUILayout.Space();
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
            {
                if (GUILayout.Button("Check (changes nothing)")) MakePlan();
                if (GUILayout.Button("Match Terrain To Road", GUILayout.Height(30))) Apply();
            }

            EditorGUILayout.HelpBox(report, reportType);
        }

        // ---------- Actions ----------

        private void Apply()
        {
            Plan plan = MakePlan();
            if (plan == null) return;

            if (plan.ClampedPoints > 0 && !EditorUtility.DisplayDialog("Road is outside the terrain's height range",
                    report + "\n\nThe terrain can't reach the road everywhere. Continue anyway?", "Continue", "Cancel"))
                return;

            TerrainData data = terrain.terrainData;
            Undo.RegisterCompleteObjectUndo(data, "Match Terrain To Road");

            HeightGrid grid = plan.Grid;
            float[,] heights = new float[grid.Depth, grid.Width];   // Unity's order is [z, x]
            float baseY = terrain.transform.position.y;

            for (int z = 0; z < grid.Depth; z++)
                for (int x = 0; x < grid.Width; x++)
                    heights[z, x] = Mathf.Clamp01((plan.Result.NewHeights[z * grid.Width + x] - baseY) / data.size.y);

            data.SetHeights(plan.StartX, plan.StartZ, heights);
            EditorUtility.SetDirty(data);

            report = "DONE. Terrain matched to road. Ctrl+Z to undo.\n\n" + report;
            Debug.Log("[RoadTerrainMatch] " + report, terrain);
        }

        /// <summary>Works out the new heights and fills in the report. Returns null if it can't run.</summary>
        private Plan MakePlan()
        {
            if (!FindReferences()) return null;

            if (!ReadRoad(out Vector3[] vertices, out int[] triangles))
                return Fail("Couldn't read any triangles from the road mesh.");

            Bounds bounds = new Bounds(vertices[0], Vector3.zero);
            foreach (Vector3 v in vertices) bounds.Encapsulate(v);

            TerrainData data = terrain.terrainData;
            Vector3 origin = terrain.transform.position;
            int resolution = data.heightmapResolution;
            float spacingX = data.size.x / (resolution - 1);
            float spacingZ = data.size.z / (resolution - 1);

            // Only load the part of the terrain near the road.
            float padding = shoulderWidth + slopeWidth + 4f * Mathf.Max(spacingX, spacingZ);
            int startX = Mathf.Max(0, Mathf.FloorToInt((bounds.min.x - padding - origin.x) / spacingX));
            int startZ = Mathf.Max(0, Mathf.FloorToInt((bounds.min.z - padding - origin.z) / spacingZ));
            int endX = Mathf.Min(resolution - 1, Mathf.CeilToInt((bounds.max.x + padding - origin.x) / spacingX));
            int endZ = Mathf.Min(resolution - 1, Mathf.CeilToInt((bounds.max.z + padding - origin.z) / spacingZ));

            if (endX <= startX || endZ <= startZ)
                return Fail($"'{road.name}' isn't above '{terrain.name}'.\nRoad centre: {bounds.center}\nTerrain corner: {origin}, size: {data.size}");

            HeightGrid grid = new HeightGrid
            {
                Width = endX - startX + 1,
                Depth = endZ - startZ + 1,
                OriginX = origin.x + startX * spacingX,
                OriginZ = origin.z + startZ * spacingZ,
                SpacingX = spacingX,
                SpacingZ = spacingZ
            };

            float[,] current = data.GetHeights(startX, startZ, grid.Width, grid.Depth);
            grid.Heights = new float[grid.Width * grid.Depth];
            for (int z = 0; z < grid.Depth; z++)
                for (int x = 0; x < grid.Width; x++)
                    grid.Heights[z * grid.Width + x] = origin.y + current[z, x] * data.size.y;

            RoadMatchResult result = RoadTerrainMatcher.Match(grid, vertices, triangles, new RoadMatchSettings
            {
                Clearance = clearance,
                ShoulderWidth = shoulderWidth,
                SlopeWidth = slopeWidth,
                SmoothingPasses = smoothingPasses
            });

            if (result.RoadPoints == 0)
                return Fail($"No terrain points were found under '{road.name}'. Is it above '{terrain.name}'?");

            Plan plan = new Plan { StartX = startX, StartZ = startZ, Grid = grid, Result = result };
            float top = origin.y + data.size.y;
            foreach (float h in result.NewHeights)
                if (h < origin.y - 0.001f || h > top + 0.001f) plan.ClampedPoints++;

            WriteReport(plan, bounds, origin, data);
            return plan;
        }

        private void WriteReport(Plan plan, Bounds bounds, Vector3 origin, TerrainData data)
        {
            RoadMatchResult r = plan.Result;
            reportType = MessageType.Info;
            report =
                $"Road size in scene: {bounds.size.x:F0} x {bounds.size.z:F0} m, {bounds.size.y:F1} m of height change\n" +
                $"Road height: {r.MinRoadHeight:F1} to {r.MaxRoadHeight:F1}\n" +
                $"Terrain can reach: {origin.y:F1} to {origin.y + data.size.y:F1}\n" +
                $"Terrain point spacing: {plan.Grid.SpacingX:F2} m\n" +
                $"Shoulder used: {RoadTerrainMatcher.GetShoulderWidth(plan.Grid, shoulderWidth):F1} m each side\n" +
                $"Points under road and shoulder: {r.RoadPoints}\n" +
                $"Biggest raise: {r.LargestRaise:F1} m, biggest cut: {r.LargestCut:F1} m";

            if (plan.ClampedPoints > 0)
            {
                Warn($"{plan.ClampedPoints} points are outside the height the terrain can reach. " +
                     "Move the road, or change the terrain's Y position / Terrain Height.");
            }

            if (bounds.min.x < origin.x || bounds.min.z < origin.z ||
                bounds.max.x > origin.x + data.size.x || bounds.max.z > origin.z + data.size.z)
            {
                Warn("Part of the road is past the edge of this terrain and will be skipped.");
            }

            // A collider using different data would leave the car driving on the OLD shape.
            TerrainCollider terrainCollider = terrain.GetComponent<TerrainCollider>();
            if (terrainCollider == null || terrainCollider.terrainData != data)
                Warn("The Terrain Collider is missing or uses different Terrain Data, so physics won't match what you see.");
        }

        // ---------- Finding and reading ----------

        /// <summary>Project rule: empty slots are filled automatically, with a warning naming the slot.</summary>
        private bool FindReferences()
        {
            if (road == null)
            {
                road = Selection.activeGameObject != null ? Selection.activeGameObject.GetComponent<MeshFilter>() : null;
                if (road == null)
                {
                    Fail("The Road slot is empty. Drag the road object in, or select it in the Hierarchy.");
                    return false;
                }
                Debug.LogWarning($"[RoadTerrainMatch] 'Road' slot was empty - using selected object '{road.name}'.", road);
            }

            if (road.sharedMesh == null)
            {
                Fail($"'{road.name}' has no mesh on its Mesh Filter.");
                return false;
            }

            if (!road.gameObject.scene.IsValid())
            {
                Fail("Use the road object in the scene, not the prefab or model in the Project window.");
                return false;
            }

            if (terrain == null)
            {
                terrain = FindTerrainUnderRoad();
                if (terrain == null)
                {
                    Fail("The Terrain slot is empty and no terrain was found under the road.");
                    return false;
                }
                Debug.LogWarning($"[RoadTerrainMatch] 'Terrain' slot was empty - using '{terrain.name}'.", terrain);
            }

            if (terrain.terrainData == null)
            {
                Fail($"'{terrain.name}' has no Terrain Data.");
                return false;
            }

            return true;
        }

        private Terrain FindTerrainUnderRoad()
        {
            Bounds mesh = road.sharedMesh.bounds;
            Vector3 centre = road.transform.TransformPoint(mesh.center);

            foreach (Terrain candidate in Terrain.activeTerrains)
            {
                if (candidate.terrainData == null) continue;
                Vector3 local = centre - candidate.transform.position;
                Vector3 size = candidate.terrainData.size;
                if (local.x >= 0f && local.z >= 0f && local.x <= size.x && local.z <= size.z) return candidate;
            }
            return null;
        }

        /// <summary>Copies the road's triangles out of the mesh and into world space.</summary>
        private bool ReadRoad(out Vector3[] vertices, out int[] triangles)
        {
            var allTriangles = new System.Collections.Generic.List<int>();

            // MeshData uses native memory, so "using" makes sure it's released.
            using (Mesh.MeshDataArray meshes = MeshUtility.AcquireReadOnlyMeshData(road.sharedMesh))
            {
                Mesh.MeshData mesh = meshes[0];

                using (var points = new NativeArray<Vector3>(mesh.vertexCount, Allocator.TempJob))
                {
                    mesh.GetVertices(points);
                    vertices = points.ToArray();
                }

                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    var subMesh = mesh.GetSubMesh(s);
                    if (subMesh.topology != MeshTopology.Triangles) continue;

                    using (var indices = new NativeArray<int>(subMesh.indexCount, Allocator.TempJob))
                    {
                        mesh.GetIndices(indices, s);
                        allTriangles.AddRange(indices.ToArray());
                    }
                }
            }

            // Mesh space -> world space. This also handles the Z-up rotation and scale.
            Matrix4x4 toWorld = road.transform.localToWorldMatrix;
            for (int i = 0; i < vertices.Length; i++) vertices[i] = toWorld.MultiplyPoint3x4(vertices[i]);

            triangles = allTriangles.ToArray();
            return vertices.Length > 0 && triangles.Length > 0;
        }

        // ---------- Messages ----------

        private void Warn(string message)
        {
            report += "\n\nWARNING: " + message;
            reportType = MessageType.Warning;
            Debug.LogWarning("[RoadTerrainMatch] " + message, terrain);
        }

        private Plan Fail(string message)
        {
            report = message;
            reportType = MessageType.Error;
            Debug.LogError("[RoadTerrainMatch] " + message);
            return null;
        }
    }
}
#endif