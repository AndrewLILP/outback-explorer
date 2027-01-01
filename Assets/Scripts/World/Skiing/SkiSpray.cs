// SkiSpray.cs
// Location: Assets/Scripts/World/Skiing/SkiSpray.cs
//
// Snow thrown up by the skis: a light dusting when gliding, a fan of snow to the
// outside of each carve, a puff on landing, and nothing in the air.
//
// The Particle System is built in code, so there's nothing to set up by hand.
// This script only decides HOW MUCH snow and WHICH WAY. Unity's Particle System
// does the rest (moving, shrinking and fading each flake).
//
// UPDATED (1 Jan 2027, speed control): changes marked "NEW (speed)".
//   - Braking sprays too, thrown forwards.
//
// SETUP: add to the Skis object (next to SkiRunMover). Adding it in the Editor
// also creates the material Assets/Materials/SkiSpray.mat and fills the slot.
// If the slot is ever empty: right-click the component header > Create Snow Material.
//
// WHY A MATERIAL FILE and not just code: a build only includes shaders that some
// asset uses. A shader found by name works in the Editor, then is missing on Steam.
//
// Steam Deck: capped at maxParticles, no collisions, no shadows.

using UnityEngine;

namespace RelaxingDrive.World
{
    [RequireComponent(typeof(SkiRunMover))]
    public class SkiSpray : MonoBehaviour
    {
        private const string ShaderName = "Universal Render Pipeline/Particles/Simple Lit";

        [Tooltip("Filled automatically. Uses URP Particles/Simple Lit, so the snow darkens at dusk with everything else.")]
        [SerializeField] private Material snowMaterial;

        [Header("How much (flakes per second at full speed)")]
        [SerializeField, Min(0f)] private float glideRate = 15f;
        [SerializeField, Min(0f)] private float carveRate = 140f;
        [Tooltip("Flakes in the puff when landing a jump.")]
        [SerializeField, Min(0)] private int landingPuff = 30;
        [Tooltip("Never more than this at once. Keeps it cheap on Steam Deck.")]
        [SerializeField, Min(10)] private int maxParticles = 250;

        [Header("Direction (metres per second)")]
        [Tooltip("How hard a carve throws snow sideways.")]
        [SerializeField, Min(0f)] private float sideThrow = 3f;
        [Tooltip("How hard snow is thrown up.")]
        [SerializeField, Min(0f)] private float upThrow = 1.6f;
        [Tooltip("How much snow is dragged along with the skier. 0 = left behind, 1 = keeps up.")]
        [SerializeField, Range(0f, 1f)] private float dragAlong = 0.45f;

        [Header("Look")]
        [SerializeField] private Color snowColour = new Color(1f, 1f, 1f, 0.75f);
        [Tooltip("Smallest and largest flake, in metres.")]
        [SerializeField] private Vector2 flakeSize = new Vector2(0.05f, 0.2f);
        [Tooltip("Where the snow comes from, in metres from the feet. Negative Z = behind.")]
        [SerializeField] private Vector3 sprayOffset = new Vector3(0f, 0.05f, -0.4f);

        private SkiRunMover skis;
        private ParticleSystem spray;
        private Transform nozzle;
        private bool wasGrounded = true;

        private void Awake()
        {
            skis = GetComponent<SkiRunMover>();
            BuildParticleSystem();
        }

        // LateUpdate: SkiRunMover has finished moving the skis by now.
        private void LateUpdate()
        {
            bool onSnow = skis.IsMoving && skis.IsGrounded;
            bool landed = onSnow && !wasGrounded;
            wasGrounded = skis.IsGrounded;

            float carve = skis.Edging; // NEW (speed): carving OR braking
            ParticleSystem.EmissionModule emission = spray.emission;
            emission.rateOverTime = onSnow ? (glideRate + carveRate * carve) * skis.Speed01 : 0f;

            if (!onSnow) return;

            Aim();
            if (landed) spray.Emit(landingPuff);
        }

        /// <summary>
        /// Adds up the three pushes on the snow as vectors. The direction of the total
        /// aims the spray, and its length is how fast the flakes leave.
        /// </summary>
        private void Aim()
        {
            Transform t = skis.transform;

            Vector3 push = t.forward * (skis.Speed * (dragAlong + 0.5f * skis.Brake)) // along with the skier; braking throws it ahead
                         - t.right * (skis.Lean * sideThrow * skis.Speed01)        // right turn throws snow left
                         + Vector3.up * upThrow;

            nozzle.position = t.position + skis.SkiRotation * sprayOffset;
            nozzle.rotation = Quaternion.LookRotation(push);

            ParticleSystem.MainModule main = spray.main;
            float speed = push.magnitude;
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.6f, speed * 1.1f);
        }

        private void BuildParticleSystem()
        {
            var holder = new GameObject("Snow Spray (generated)");
            nozzle = holder.transform;
            nozzle.SetParent(transform, false);

            spray = holder.AddComponent<ParticleSystem>();
            spray.Stop(); // some settings can't be changed while it's playing

            ParticleSystem.MainModule main = spray.main;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World; // flakes stay behind in the air
            main.maxParticles = maxParticles;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.75f);
            main.startSize = new ParticleSystem.MinMaxCurve(flakeSize.x, flakeSize.y);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = snowColour;
            main.gravityModifier = 0.5f; // light, powdery fall

            ParticleSystem.EmissionModule emission = spray.emission;
            emission.rateOverTime = 0f;

            ParticleSystem.ShapeModule shape = spray.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 16f;
            shape.radius = 0.25f; // about as wide as both skis

            // Fade out instead of popping.
            var fade = new Gradient();
            fade.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.7f, 0.4f), new GradientAlphaKey(0f, 1f) });
            ParticleSystem.ColorOverLifetimeModule colour = spray.colorOverLifetime;
            colour.enabled = true;
            colour.color = new ParticleSystem.MinMaxGradient(fade);

            // Spread out like powder as it goes.
            ParticleSystem.SizeOverLifetimeModule size = spray.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 1.5f));

            var particleRenderer = holder.GetComponent<ParticleSystemRenderer>();
            particleRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            particleRenderer.material = GetMaterial();

            spray.Play();
        }

        private Material GetMaterial()
        {
            Material material;
            if (snowMaterial != null)
            {
                material = new Material(snowMaterial); // a copy, so the asset isn't changed
            }
            else
            {
                Debug.LogWarning("[SkiSpray] 'snowMaterial' slot is empty - made a temporary one. The spray will be MISSING " +
                                 "in builds until you right-click the component header > Create Snow Material.", this);
                Shader shader = Shader.Find(ShaderName);
                if (shader == null) return null;
                material = new Material(shader);
                MakeTransparent(material);
            }

            // A soft round dot, drawn in code. Without it each flake would be a square.
            if (material.GetTexture("_BaseMap") == null) material.SetTexture("_BaseMap", CreateSoftDot());
            return material;
        }

        private static Texture2D CreateSoftDot()
        {
            const int size = 32;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Generated snow dot",
                wrapMode = TextureWrapMode.Clamp
            };

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    // Distance from the middle: 0 = centre, 1 = edge.
                    float dx = (x + 0.5f) / size * 2f - 1f;
                    float dy = (y + 0.5f) / size * 2f - 1f;
                    float edge = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.SmoothStep(0f, 1f, edge)));
                }
            }
            texture.Apply();
            return texture;
        }

        /// <summary>The same settings as choosing Surface Type = Transparent, Blending = Alpha in the Inspector.</summary>
        private static void MakeTransparent(Material material)
        {
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.SetOverrideTag("RenderType", "Transparent");
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        }

#if UNITY_EDITOR
        // Runs when the component is first added. Delayed one tick, because Unity
        // doesn't like assets being created in the middle of adding a component.
        private void Reset()
        {
            UnityEditor.EditorApplication.delayCall += () =>
            {
                if (this != null && snowMaterial == null) CreateSnowMaterial();
            };
        }

        [ContextMenu("Create Snow Material")]
        private void CreateSnowMaterial()
        {
            const string folder = "Assets/Materials";
            const string path = folder + "/SkiSpray.mat";

            var material = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                Shader shader = Shader.Find(ShaderName);
                if (shader == null)
                {
                    Debug.LogWarning($"[SkiSpray] Shader '{ShaderName}' not found - is this a URP project?", this);
                    return;
                }

                if (!UnityEditor.AssetDatabase.IsValidFolder(folder))
                    UnityEditor.AssetDatabase.CreateFolder("Assets", "Materials");

                material = new Material(shader);
                MakeTransparent(material);
                UnityEditor.AssetDatabase.CreateAsset(material, path);
            }

            UnityEditor.Undo.RecordObject(this, "Assign snow material");
            snowMaterial = material;
            UnityEditor.EditorUtility.SetDirty(this);
            Debug.Log($"[SkiSpray] Using {path}", this);
        }
#endif
    }
}