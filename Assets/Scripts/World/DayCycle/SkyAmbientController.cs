// SkyAmbientController.cs
// Location: Assets/Scripts/World/DayCycle/SkyAmbientController.cs
//
// Makes the WORLD match the sun: every frame it blends, from SkyAmbientData,
//   - the skybox's Tint and Exposure (RCC_Sky, Skybox/6 Sided shader)
//   - the ambient light - the light that fills shadows and shaded sides
//   - the fog colour
//   - reflection strength (so the lake doesn't mirror a bright midday sky at dusk)
// using the same "period + progress" timeline as SunLightController.
//
// THREE THINGS WORTH KNOWING
// 1. A COPY of the skybox material is edited, never RCC_Sky itself. Changing a
//    material asset in Play mode changes the FILE - your sky would stay dusky
//    after you stop playing. On destroy the original is put back.
// 2. Ambient is switched from "Skybox" to "Gradient" (Trilight) at runtime.
//    With "Skybox", Unity calculates ambient from the sky picture once, so
//    tinting the sky wouldn't darken the shade. Gradient takes 3 colours we
//    set directly every frame - exact control and very cheap (good for the Deck).
//    Your Lighting window setting is untouched; it's put back on destroy.
// 3. Fog ON with Linear mode is assumed (your current setting); only its
//    colour changes.
//
// Setup: add to the DayCycle GameObject (next to TimeOfDayManager) and drag
// a SkyAmbientData asset into the slot.

using UnityEngine;
using UnityEngine.Rendering;

namespace RelaxingDrive.World
{
    public class SkyAmbientController : MonoBehaviour
    {
        private static readonly int TintId = Shader.PropertyToID("_Tint");
        private static readonly int ExposureId = Shader.PropertyToID("_Exposure");

        [Header("References")]
        [Tooltip("Sky/ambient keyframes. If empty: loads Resources/SkyAmbientData, else built-in defaults.")]
        [SerializeField] private SkyAmbientData skyData;

        [Tooltip("Found automatically if left empty.")]
        [SerializeField] private TimeOfDayManager timeOfDay;

        [Header("What to drive")]
        [SerializeField] private bool driveSkybox = true;
        [SerializeField] private bool driveAmbient = true;
        [SerializeField] private bool driveFog = true;
        [SerializeField] private bool driveReflections = true;

        [SerializeField] private bool showDebugLogs = true;

        // Originals, restored on destroy (scene unload, pause, stopping Play).
        private Material originalSkybox;
        private Material runtimeSkybox;
        private AmbientMode originalAmbientMode;
        private Color originalAmbientSky, originalAmbientEquator, originalAmbientGround;
        private Color originalFogColour;
        private float originalReflectionIntensity;
        private bool hasSkyProperties;

        // Same dawn-fade idea as SunLightController.
        private SkyKeyframe lastApplied;
        private bool hasApplied;
        private SkyKeyframe dawnFrom;
        private float dawnElapsed;
        private bool isDawnFading;

        #region Unity Lifecycle

        private void Awake()
        {
            ResolveData();
            CaptureOriginals();
            CreateRuntimeSkybox();

            if (driveAmbient) RenderSettings.ambientMode = AmbientMode.Trilight;
        }

        private void Start()
        {
            ResolveTimeOfDay();
            if (timeOfDay == null) return;

            timeOfDay.OnNewDay += HandleNewDay;
            timeOfDay.OnTimeSet += HandleTimeSet;

            if (timeOfDay.Data != null && timeOfDay.Data.PeriodCount != skyData.KeyframeCount)
                Debug.LogWarning($"[SkyAmbientController] DayCycleData has {timeOfDay.Data.PeriodCount} periods but " +
                                 $"SkyAmbientData has {skyData.KeyframeCount} keyframes - extra periods use End Of Day.", this);
        }

        private void OnDestroy()
        {
            if (timeOfDay != null)
            {
                timeOfDay.OnNewDay -= HandleNewDay;
                timeOfDay.OnTimeSet -= HandleTimeSet;
            }
            RestoreOriginals();
        }

        private void Update()
        {
            if (timeOfDay == null || skyData == null) return;

            SkyKeyframe target = EvaluateTimeline();

            if (isDawnFading && timeOfDay.Data != null)
            {
                dawnElapsed += Time.deltaTime;
                float t = Mathf.Clamp01(dawnElapsed / timeOfDay.Data.DawnTransitionSeconds);
                target = SkyKeyframe.Lerp(dawnFrom, target, Mathf.SmoothStep(0f, 1f, t));
                if (t >= 1f) isDawnFading = false;
            }

            Apply(target);
        }

        #endregion

        #region Blending

        private SkyKeyframe EvaluateTimeline()
        {
            int index = timeOfDay.PeriodIndex;
            return SkyKeyframe.Lerp(skyData.GetAtStartOf(index), skyData.GetAtStartOf(index + 1), timeOfDay.PeriodProgress);
        }

        private void Apply(SkyKeyframe key)
        {
            if (driveSkybox && runtimeSkybox != null && hasSkyProperties)
            {
                runtimeSkybox.SetColor(TintId, key.skyTint);
                runtimeSkybox.SetFloat(ExposureId, key.skyExposure);
            }

            if (driveAmbient)
            {
                RenderSettings.ambientSkyColor = key.ambientSky;
                RenderSettings.ambientEquatorColor = key.ambientEquator;
                RenderSettings.ambientGroundColor = key.ambientGround;
            }

            if (driveFog) RenderSettings.fogColor = key.fogColour;
            if (driveReflections) RenderSettings.reflectionIntensity = key.reflectionIntensity;

            lastApplied = key;
            hasApplied = true;
        }

        private void HandleNewDay(int dayNumber)
        {
            dawnFrom = hasApplied ? lastApplied : skyData.GetAtStartOf(skyData.KeyframeCount);
            dawnElapsed = 0f;
            isDawnFading = true;
        }

        // A restored time (resume / save load) shows straight away - no fade.
        private void HandleTimeSet(Core.TimeOfDayState state) => isDawnFading = false;

        #endregion

        #region Originals

        private void CaptureOriginals()
        {
            originalSkybox = RenderSettings.skybox;
            originalAmbientMode = RenderSettings.ambientMode;
            originalAmbientSky = RenderSettings.ambientSkyColor;
            originalAmbientEquator = RenderSettings.ambientEquatorColor;
            originalAmbientGround = RenderSettings.ambientGroundColor;
            originalFogColour = RenderSettings.fogColor;
            originalReflectionIntensity = RenderSettings.reflectionIntensity;
        }

        private void CreateRuntimeSkybox()
        {
            if (!driveSkybox) return;

            if (originalSkybox == null)
            {
                Debug.LogWarning("[SkyAmbientController] No Skybox Material in Lighting > Environment - sky won't change.", this);
                return;
            }

            // Copy: edits go to this temporary material, never the RCC_Sky asset.
            runtimeSkybox = new Material(originalSkybox) { name = originalSkybox.name + " (Day Cycle)" };
            RenderSettings.skybox = runtimeSkybox;

            hasSkyProperties = runtimeSkybox.HasProperty(TintId) && runtimeSkybox.HasProperty(ExposureId);
            if (!hasSkyProperties)
                Debug.LogWarning($"[SkyAmbientController] Skybox shader '{runtimeSkybox.shader.name}' has no _Tint/_Exposure - " +
                                 "sky colour won't change (ambient and fog still will).", this);
            else if (showDebugLogs)
                Debug.Log($"[SkyAmbientController] Driving a copy of '{originalSkybox.name}' ({runtimeSkybox.shader.name})");
        }

        private void RestoreOriginals()
        {
            if (runtimeSkybox != null)
            {
                RenderSettings.skybox = originalSkybox;
                Destroy(runtimeSkybox);
                runtimeSkybox = null;
            }

            RenderSettings.ambientMode = originalAmbientMode;
            RenderSettings.ambientSkyColor = originalAmbientSky;
            RenderSettings.ambientEquatorColor = originalAmbientEquator;
            RenderSettings.ambientGroundColor = originalAmbientGround;
            RenderSettings.fogColor = originalFogColour;
            RenderSettings.reflectionIntensity = originalReflectionIntensity;
        }

        #endregion

        #region Reference Fallbacks

        private void ResolveData()
        {
            if (skyData != null && skyData.IsValid) return;

            skyData = Resources.Load<SkyAmbientData>("SkyAmbientData");
            if (skyData != null && skyData.IsValid)
            {
                Debug.LogWarning("[SkyAmbientController] Sky Data slot was empty - loaded Resources/SkyAmbientData.", this);
                return;
            }

            skyData = ScriptableObject.CreateInstance<SkyAmbientData>();
            Debug.LogWarning("[SkyAmbientController] No Sky Ambient Data assigned - using built-in defaults. " +
                             "Create one via Create > Sunday Drive > Sky Ambient Data.", this);
        }

        private void ResolveTimeOfDay()
        {
            if (timeOfDay != null) return;

            timeOfDay = GetComponent<TimeOfDayManager>();
            if (timeOfDay == null) timeOfDay = TimeOfDayManager.Instance;
            if (timeOfDay == null) timeOfDay = FindFirstObjectByType<TimeOfDayManager>();

            if (timeOfDay != null)
                Debug.LogWarning($"[SkyAmbientController] Time Of Day slot was empty - auto-found it on '{timeOfDay.name}'. " +
                                 "Drag it into the slot to silence this warning.", this);
            else
                Debug.LogWarning("[SkyAmbientController] No TimeOfDayManager in the scene - sky won't change.", this);
        }

        #endregion
    }
}