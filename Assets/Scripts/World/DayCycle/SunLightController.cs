// SunLightController.cs
// Location: Assets/Scripts/World/DayCycle/SunLightController.cs
//
// The day's LOOK. Every frame it asks TimeOfDayManager "which period, how far
// through?" and blends the Directional Light (rotation, colour, intensity)
// between that period's keyframe and the next one in DayCycleData.
//
// New day: Dusk ends near-dark, Morning starts bright. Jumping straight there
// would "pop", so on OnNewDay this fades from the last light shown to the
// Morning light over DayCycleData's Dawn Transition Seconds.
//
// Why separate from the clock? Single Responsibility: the clock could drive
// other things (sky, fog, streetlights) later, each with its own small
// controller, without the clock changing at all.
//
// UPDATED (28 Nov 2026, stage 2): listens to OnTimeSet so a resumed/loaded
// time snaps into place. Changes are marked "NEW (time save)".
//
// Setup: add to the scene's Directional Light. The light's Mode must be
// REALTIME - baked/mixed shadows can't follow a moving sun.

using UnityEngine;

namespace RelaxingDrive.World
{
    public class SunLightController : MonoBehaviour
    {
        [Header("References")]
        [Tooltip("The Directional Light to drive. Found automatically if left empty.")]
        [SerializeField] private Light sunLight;

        [Tooltip("Found automatically if left empty.")]
        [SerializeField] private TimeOfDayManager timeOfDay;

        [Header("Options")]
        [Tooltip("Also register this light as RenderSettings.sun, so a procedural skybox's sun disc follows it.")]
        [SerializeField] private bool setAsSkyboxSun = true;

        // The light shown last frame - the starting point of the dawn fade.
        private LightKeyframe lastApplied;
        private bool hasApplied;

        // Dawn fade state
        private LightKeyframe dawnFrom;
        private float dawnElapsed;
        private bool isDawnFading;

        #region Unity Lifecycle

        private void Awake()
        {
            ResolveLight();
        }

        // Subscribe in Start: every Awake() has run, so TimeOfDayManager.Instance is set.
        private void Start()
        {
            ResolveTimeOfDay();

            if (timeOfDay != null)
            {
                timeOfDay.OnNewDay += HandleNewDay;
                timeOfDay.OnTimeSet += HandleTimeSet;   // NEW (time save)
            }

            if (sunLight != null && setAsSkyboxSun)
                RenderSettings.sun = sunLight;
        }

        private void OnDestroy()
        {
            if (timeOfDay != null)
            {
                timeOfDay.OnNewDay -= HandleNewDay;
                timeOfDay.OnTimeSet -= HandleTimeSet;   // NEW (time save)
            }
        }

        private void Update()
        {
            if (sunLight == null || timeOfDay == null || timeOfDay.Data == null) return;

            LightKeyframe target = EvaluateTimeline();

            if (isDawnFading)
            {
                dawnElapsed += Time.deltaTime;
                float t = Mathf.Clamp01(dawnElapsed / timeOfDay.Data.DawnTransitionSeconds);

                // SmoothStep eases in and out, so the dawn feels gentle, not mechanical.
                target = LightKeyframe.Lerp(dawnFrom, target, Mathf.SmoothStep(0f, 1f, t));
                if (t >= 1f) isDawnFading = false;
            }

            Apply(target);
        }

        #endregion

        #region Blending

        /// <summary>Where the sun should be right now, according to the clock.</summary>
        private LightKeyframe EvaluateTimeline()
        {
            DayCycleData data = timeOfDay.Data;
            int index = timeOfDay.PeriodIndex;

            LightKeyframe from = data.GetLightAtStartOf(index);
            LightKeyframe to = data.GetLightAtStartOf(index + 1); // past Dusk = End Of Day Light

            return LightKeyframe.Lerp(from, to, timeOfDay.PeriodProgress);
        }

        private void Apply(LightKeyframe key)
        {
            // X = how high (pitch down towards the ground), Y = compass direction.
            sunLight.transform.rotation = Quaternion.Euler(key.sunElevation, key.sunAzimuth, 0f);
            sunLight.color = key.colour;
            sunLight.intensity = key.intensity;

            lastApplied = key;
            hasApplied = true;
        }

        private void HandleNewDay(int dayNumber)
        {
            // Fade from whatever the player was just looking at.
            dawnFrom = hasApplied ? lastApplied : timeOfDay.Data.GetLightAtStartOf(timeOfDay.Data.PeriodCount);
            dawnElapsed = 0f;
            isDawnFading = true;
        }

        // NEW (time save): a restored time should show straight away - cancel any
        // dawn fade so the sun snaps to the loaded time instead of drifting there.
        private void HandleTimeSet(Core.TimeOfDayState state)
        {
            isDawnFading = false;
        }

        #endregion

        #region Reference Fallbacks

        private void ResolveLight()
        {
            if (sunLight != null) return;

            sunLight = GetComponent<Light>();
            if (sunLight == null) sunLight = RenderSettings.sun;

            if (sunLight == null)
            {
                foreach (Light candidate in FindObjectsByType<Light>(FindObjectsSortMode.None))
                {
                    if (candidate.type == LightType.Directional) { sunLight = candidate; break; }
                }
            }

            if (sunLight != null)
                Debug.LogWarning($"[SunLightController] Sun Light slot was empty - auto-found '{sunLight.name}'. " +
                                 "Drag it into the slot to silence this warning.", this);
            else
                Debug.LogWarning("[SunLightController] No Directional Light found - the sun won't move.", this);
        }

        private void ResolveTimeOfDay()
        {
            if (timeOfDay != null) return;

            timeOfDay = GetComponent<TimeOfDayManager>();
            if (timeOfDay == null) timeOfDay = TimeOfDayManager.Instance;
            if (timeOfDay == null) timeOfDay = FindFirstObjectByType<TimeOfDayManager>();

            if (timeOfDay != null)
                Debug.LogWarning($"[SunLightController] Time Of Day slot was empty - auto-found it on '{timeOfDay.name}'. " +
                                 "Drag it into the slot to silence this warning.", this);
            else
                Debug.LogWarning("[SunLightController] No TimeOfDayManager in the scene - the sun won't move.", this);
        }

        #endregion
    }
}