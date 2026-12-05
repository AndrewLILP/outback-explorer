// WaterSurfaceScroller.cs
// Location: Assets/Scripts/World/WaterSurfaceScroller.cs
//
// Makes still water feel alive by slowly sliding its textures:
//   Layer 1 - the material's main maps (Base Map + Normal Map share one offset
//             in URP/Lit) drift in one direction.
//   Layer 2 - OPTIONAL: the Detail Normal Map drifts in a different direction.
//             Two ripple patterns crossing each other never visibly repeat,
//             which reads as moving water rather than a sliding picture.
//
// HOW IT WORKS
// A texture's "offset" shifts where the texture starts on the surface. Adding a
// tiny amount every frame makes it drift. Offset 1.0 = one full texture repeat,
// so 0.02 per second = one repeat every 50 seconds: slow and calm.
// Mathf.Repeat keeps the value between 0 and 1, so it never grows huge and
// loses float precision after a long session (the ripples would start to jitter).
//
// MATERIAL COPY (same lesson as the skybox):
// renderer.material gives this object its OWN copy of the material, so the
// Water Pool asset is never changed in Play mode. The copy is destroyed with
// this object.
//
// Uses Time.deltaTime, so the water freezes along with everything else when
// Time.timeScale = 0 (e.g. the planned photo mode).
//
// Performance: two Vector2 updates per frame - effectively free, Deck included.
// The optional detail layer adds one extra texture read per water pixel; check
// Deck FPS if you turn it on for a big lake.
//
// Setup: add to the water GameObject (the one with the Mesh Renderer).

using UnityEngine;

namespace RelaxingDrive.World
{
    public class WaterSurfaceScroller : MonoBehaviour
    {
        // Shader property names used by URP/Lit.
        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int DetailMapId = Shader.PropertyToID("_DetailAlbedoMap"); // detail maps share this tiling/offset
        private static readonly int DetailNormalId = Shader.PropertyToID("_DetailNormalMap");

        [Header("References")]
        [Tooltip("The water's renderer. Found automatically on this object (or its children) if left empty.")]
        [SerializeField] private Renderer waterRenderer;

        [Header("Layer 1 - main maps")]
        [Tooltip("Drift in texture repeats per second. Keep it small: 0.005 - 0.03 feels calm.")]
        [SerializeField] private Vector2 mainScrollSpeed = new Vector2(0.015f, 0.008f);

        [Header("Layer 2 - detail normal (optional)")]
        [Tooltip("Only used if the material has a Detail Inputs > Normal Map assigned.")]
        [SerializeField] private bool scrollDetail = true;

        [Tooltip("Use a different direction from Layer 1 so the ripples cross.")]
        [SerializeField] private Vector2 detailScrollSpeed = new Vector2(-0.010f, 0.012f);

        [SerializeField] private bool showDebugLogs = true;

        private Material waterMaterial;   // this object's own copy
        private Vector2 mainOffset;
        private Vector2 detailOffset;
        private bool hasDetail;

        private void Awake()
        {
            ResolveRenderer();
            if (waterRenderer == null) return;

            // .material (not .sharedMaterial) = a per-object copy; the asset stays untouched.
            waterMaterial = waterRenderer.material;

            // Start from whatever offsets are set in the material, so Inspector values still count.
            mainOffset = waterMaterial.GetTextureOffset(BaseMapId);

            hasDetail = scrollDetail
                        && waterMaterial.HasProperty(DetailNormalId)
                        && waterMaterial.GetTexture(DetailNormalId) != null;

            if (hasDetail)
                detailOffset = waterMaterial.GetTextureOffset(DetailMapId);
            else if (scrollDetail && showDebugLogs)
                Debug.Log("[WaterSurfaceScroller] No Detail Normal Map on the material - only Layer 1 will move.", this);
        }

        private void Update()
        {
            if (waterMaterial == null) return;

            float dt = Time.deltaTime;

            mainOffset = Wrap(mainOffset + mainScrollSpeed * dt);
            waterMaterial.SetTextureOffset(BaseMapId, mainOffset);

            if (hasDetail)
            {
                detailOffset = Wrap(detailOffset + detailScrollSpeed * dt);
                waterMaterial.SetTextureOffset(DetailMapId, detailOffset);
            }
        }

        private void OnDestroy()
        {
            // The copy made by .material isn't cleaned up automatically.
            if (waterMaterial != null) Destroy(waterMaterial);
        }

        /// <summary>Keep each offset between 0 and 1 - it looks identical and stays precise.</summary>
        private static Vector2 Wrap(Vector2 v) => new Vector2(Mathf.Repeat(v.x, 1f), Mathf.Repeat(v.y, 1f));

        // Fallback: this object, then its children. (Not a scene-wide search -
        // any random renderer in the scene would be the wrong one to animate.)
        private void ResolveRenderer()
        {
            if (waterRenderer != null) return;

            waterRenderer = GetComponent<Renderer>();
            if (waterRenderer == null) waterRenderer = GetComponentInChildren<Renderer>();

            if (waterRenderer != null)
                Debug.LogWarning($"[WaterSurfaceScroller] Water Renderer slot was empty - using '{waterRenderer.name}'. " +
                                 "Drag it into the slot to silence this warning.", this);
            else
                Debug.LogWarning("[WaterSurfaceScroller] No Renderer on this object or its children - water won't move.", this);
        }
    }
}