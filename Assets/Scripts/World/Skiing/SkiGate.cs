// SkiGate.cs
// Location: Assets/Scripts/World/Skiing/SkiGate.cs
//
// Two flags to ski between. The poles are built in code when the scene starts,
// so there's no model to import. Missing a gate does nothing at all.
//
// This class builds the gate, answers "did the skier go through me?" and wobbles.
// SkiGateChime (on the skis) does the asking and plays the sound.
//
// SETUP:
//   1. Empty GameObject "SkiGate_01" on the run. Add SkiGate. Adding it in the
//      Editor also creates Assets/Materials/SkiGate.mat and fills the slot.
//   2. Turn it so the blue arrow points along the run (up or down, either works).
//   3. Height doesn't matter much: each pole finds the snow by itself. The
//      Scene view shows where the poles will stand.
//   4. Ctrl+D and slide the copy down the run for the next gate.

using System.Collections.Generic;
using UnityEngine;

namespace RelaxingDrive.World
{
    public class SkiGate : MonoBehaviour
    {
        private const string ShaderName = "Universal Render Pipeline/Lit";

        [Header("Gate")]
        [Tooltip("Gap between the poles, in metres. Keep it narrower than the run, or it can't be missed.")]
        [SerializeField, Min(0.5f)] private float width = 1.6f;
        [SerializeField, Min(0.3f)] private float poleHeight = 1.3f;
        [Tooltip("Ski gates usually alternate red and blue down the run.")]
        [SerializeField] private Color colour = new Color(0.85f, 0.12f, 0.1f);

        [Header("Look")]
        [Tooltip("Filled automatically when the component is added.")]
        [SerializeField] private Material gateMaterial;
        [Tooltip("How far the poles wobble when you ski through, in degrees.")]
        [SerializeField, Range(0f, 30f)] private float wobbleDegrees = 10f;

        private const float PoleThickness = 0.05f;
        private const float HeightTolerance = 5f;   // jumping through still counts
        private const float WobbleSeconds = 1.2f;

        private static readonly List<SkiGate> registered = new List<SkiGate>();

        private readonly Transform[] poles = new Transform[2];
        private float wobbleTime = WobbleSeconds; // finished = standing still

        private void OnEnable() => registered.Add(this);
        private void OnDisable() => registered.Remove(this);

        private void Start() => Build();

        #region Passing through

        /// <summary>The gate passed through moving from 'from' to 'to', or null.</summary>
        public static SkiGate FindCrossed(Vector3 from, Vector3 to)
        {
            foreach (SkiGate gate in registered)
                if (gate.WasCrossed(from, to)) return gate;
            return null;
        }

        private bool WasCrossed(Vector3 from, Vector3 to)
        {
            Vector3 centre = transform.position;
            if (Mathf.Abs(to.y - centre.y) > HeightTolerance) return false;

            GetAxes(out Vector3 forward, out Vector3 right);

            // Which side of the line are we on, before and after? Different signs = crossed.
            float before = Vector3.Dot(from - centre, forward);
            float after = Vector3.Dot(to - centre, forward);
            if ((before < 0f) == (after < 0f)) return false;

            // Exactly where between the two points the line was crossed.
            float t = before / (before - after);
            Vector3 crossing = Vector3.Lerp(from, to, t);
            return Mathf.Abs(Vector3.Dot(crossing - centre, right)) <= width * 0.5f;
        }

        /// <summary>Give the poles a friendly wobble.</summary>
        public void Wobble() => wobbleTime = 0f;

        private void Update()
        {
            if (wobbleTime >= WobbleSeconds) return;
            wobbleTime = Mathf.Min(wobbleTime + Time.deltaTime, WobbleSeconds);

            // A swing that dies away: sine for the swing, (1 - t)² for the dying away.
            float left = 1f - wobbleTime / WobbleSeconds;
            float angle = Mathf.Sin(wobbleTime * 14f) * left * left * wobbleDegrees;

            for (int i = 0; i < poles.Length; i++)
                if (poles[i] != null)
                    poles[i].localRotation = Quaternion.Euler(angle, 0f, i == 0 ? angle : -angle);
        }

        #endregion

        #region Building the poles

        private void Build()
        {
            Material material = GetMaterial();
            GetAxes(out Vector3 forward, out Vector3 right);

            // Flat and unscaled, so the poles stand straight however this object is tilted.
            Transform holder = new GameObject("Poles (generated)").transform;
            holder.SetPositionAndRotation(transform.position, Quaternion.LookRotation(forward, Vector3.up));
            holder.SetParent(transform, true);

            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? -1f : 1f;

                // Pivot at the snow, so the pole wobbles from its base.
                Transform pole = new GameObject(i == 0 ? "Pole Left" : "Pole Right").transform;
                pole.SetPositionAndRotation(SnapToSnow(transform.position + right * (side * width * 0.5f)), holder.rotation);
                pole.SetParent(holder, true);
                poles[i] = pole;

                // Unity's cylinder is 2 m tall, so scale Y is half the height we want.
                AddPart(PrimitiveType.Cylinder, pole, material,
                        new Vector3(0f, poleHeight * 0.5f, 0f),
                        new Vector3(PoleThickness, poleHeight * 0.5f, PoleThickness));

                // Flag on the outside, so the gap stays clear.
                AddPart(PrimitiveType.Cube, pole, material,
                        new Vector3(side * 0.2f, poleHeight - 0.14f, 0f),
                        new Vector3(0.36f, 0.24f, 0.015f));
            }
        }

        private static void AddPart(PrimitiveType type, Transform parent, Material material, Vector3 position, Vector3 scale)
        {
            GameObject part = GameObject.CreatePrimitive(type);

            // No collider: the skier must never ride up a pole as if it were snow.
            Collider partCollider = part.GetComponent<Collider>();
            partCollider.enabled = false; // Destroy only happens at the end of the frame
            Destroy(partCollider);

            part.transform.SetParent(parent, false);
            part.transform.localPosition = position;
            part.transform.localScale = scale;
            part.GetComponent<Renderer>().sharedMaterial = material;
        }

        /// <summary>One coloured copy of the material, shared by all four parts of this gate.</summary>
        private Material GetMaterial()
        {
            Material material;
            if (gateMaterial != null)
            {
                material = new Material(gateMaterial);
            }
            else
            {
                Debug.LogWarning($"[SkiGate] '{name}': 'gateMaterial' slot is empty - made a temporary one, which may be " +
                                 "missing in builds. Right-click the component header > Create Gate Material.", this);
                Shader shader = Shader.Find(ShaderName);
                if (shader == null) return null;
                material = new Material(shader);
            }

            material.SetColor("_BaseColor", colour); // URP's colour is _BaseColor, not _Color
            return material;
        }

        private void GetAxes(out Vector3 forward, out Vector3 right)
        {
            forward = transform.forward;
            forward.y = 0f;
            forward = forward.sqrMagnitude > 0.0001f ? forward.normalized : Vector3.forward;
            right = Vector3.Cross(Vector3.up, forward);
        }

        /// <summary>The snow under a point, looking from 3 m above to 10 m below. Keeps the point if there's none.</summary>
        private static Vector3 SnapToSnow(Vector3 point)
        {
            return Physics.Raycast(point + Vector3.up * 3f, Vector3.down, out RaycastHit hit, 13f,
                                   Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                ? hit.point
                : point;
        }

        #endregion

        // Scene view: the poles, where they'll really stand.
        private void OnDrawGizmos()
        {
            if (Application.isPlaying) return;

            GetAxes(out Vector3 forward, out Vector3 right);
            Gizmos.color = colour;

            Vector3 leftBase = SnapToSnow(transform.position - right * (width * 0.5f));
            Vector3 rightBase = SnapToSnow(transform.position + right * (width * 0.5f));
            Vector3 up = Vector3.up * poleHeight;

            Gizmos.DrawLine(leftBase, leftBase + up);
            Gizmos.DrawLine(rightBase, rightBase + up);
            Gizmos.DrawWireSphere(leftBase + up, 0.1f);
            Gizmos.DrawWireSphere(rightBase + up, 0.1f);
            Gizmos.DrawLine(leftBase, rightBase);
            Gizmos.DrawLine((leftBase + rightBase) * 0.5f, (leftBase + rightBase) * 0.5f + forward);
        }

#if UNITY_EDITOR
        private void Reset()
        {
            UnityEditor.EditorApplication.delayCall += () =>
            {
                if (this != null && gateMaterial == null) CreateGateMaterial();
            };
        }

        [ContextMenu("Create Gate Material")]
        private void CreateGateMaterial()
        {
            const string folder = "Assets/Materials";
            const string path = folder + "/SkiGate.mat";

            var material = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                Shader shader = Shader.Find(ShaderName);
                if (shader == null)
                {
                    Debug.LogWarning($"[SkiGate] Shader '{ShaderName}' not found - is this a URP project?", this);
                    return;
                }

                if (!UnityEditor.AssetDatabase.IsValidFolder(folder))
                    UnityEditor.AssetDatabase.CreateFolder("Assets", "Materials");

                material = new Material(shader);
                material.SetFloat("_Smoothness", 0.2f);
                UnityEditor.AssetDatabase.CreateAsset(material, path);
            }

            UnityEditor.Undo.RecordObject(this, "Assign gate material");
            gateMaterial = material;
            UnityEditor.EditorUtility.SetDirty(this);
            Debug.Log($"[SkiGate] Using {path}", this);
        }
#endif
    }
}