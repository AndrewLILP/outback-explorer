// SkyAmbientData.cs
// Location: Assets/Scripts/World/DayCycle/SkyAmbientData.cs
//
// The SKY and AMBIENT look for each period of the day - the partner of the
// sun values in DayCycleData. SkyAmbientController reads this.
//
// Keyframes match DayCycleData's periods BY ORDER:
//   element 0 = Morning, 1 = Afternoon, 2 = Golden hour, 3 = Dusk,
//   then End Of Day (what Dusk blends towards).
// If you add or remove a period in DayCycleData, do the same here
// (the controller warns if the counts don't match).
//
// WHY A SEPARATE ASSET (not more fields in DayCycleData)?
//   1. Your existing DayCycleData asset keeps working untouched - new fields
//      added to it would load as black/zero and turn the sky dark.
//   2. Single Responsibility: timeline + sun in one asset, sky + ambient in
//      another. Each can be swapped on its own (e.g. a "stormy day" sky).
//
// Create one: Create > Sunday Drive > Sky Ambient Data. Defaults are tuned
// for the RCC_Sky cloud skybox and warm golden-hour fog.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace RelaxingDrive.World
{
    [CreateAssetMenu(fileName = "SkyAmbientData", menuName = "Sunday Drive/Sky Ambient Data")]
    public class SkyAmbientData : ScriptableObject
    {
        [Tooltip("One per DayCycleData period, same order: Morning, Afternoon, Golden hour, Dusk.")]
        [SerializeField] private List<SkyKeyframe> periodKeyframes = new List<SkyKeyframe>
        {
            // Morning: soft, slightly warm, light haze
            new SkyKeyframe("Morning",
                skyTint: new Color(0.55f, 0.50f, 0.47f), skyExposure: 1.00f,
                ambientSky: new Color(0.62f, 0.66f, 0.75f), ambientEquator: new Color(0.55f, 0.52f, 0.48f),
                ambientGround: new Color(0.25f, 0.23f, 0.20f),
                fog: new Color(0.85f, 0.82f, 0.78f), reflections: 1.00f),

            // Afternoon: neutral, brightest (0.5 grey tint = the skybox's own colours)
            new SkyKeyframe("Afternoon",
                skyTint: new Color(0.50f, 0.50f, 0.50f), skyExposure: 1.10f,
                ambientSky: new Color(0.70f, 0.75f, 0.85f), ambientEquator: new Color(0.60f, 0.60f, 0.58f),
                ambientGround: new Color(0.30f, 0.28f, 0.25f),
                fog: new Color(0.82f, 0.86f, 0.90f), reflections: 1.00f),

            // Golden hour: warm sky, amber fog (close to your current peach fog)
            new SkyKeyframe("Golden hour",
                skyTint: new Color(0.62f, 0.48f, 0.36f), skyExposure: 0.90f,
                ambientSky: new Color(0.60f, 0.55f, 0.55f), ambientEquator: new Color(0.65f, 0.48f, 0.35f),
                ambientGround: new Color(0.25f, 0.20f, 0.15f),
                fog: new Color(1.00f, 0.75f, 0.50f), reflections: 0.90f),

            // Dusk: rose and lilac, dimmer
            new SkyKeyframe("Dusk",
                skyTint: new Color(0.55f, 0.38f, 0.40f), skyExposure: 0.60f,
                ambientSky: new Color(0.35f, 0.32f, 0.45f), ambientEquator: new Color(0.45f, 0.30f, 0.28f),
                ambientGround: new Color(0.15f, 0.12f, 0.12f),
                fog: new Color(0.70f, 0.45f, 0.40f), reflections: 0.60f),
        };

        [Tooltip("What Dusk blends towards: the last light before the new day.")]
        [SerializeField] private SkyKeyframe endOfDay = new SkyKeyframe("End of day",
            skyTint: new Color(0.35f, 0.30f, 0.42f), skyExposure: 0.35f,
            ambientSky: new Color(0.20f, 0.20f, 0.30f), ambientEquator: new Color(0.25f, 0.18f, 0.20f),
            ambientGround: new Color(0.08f, 0.07f, 0.08f),
            fog: new Color(0.35f, 0.28f, 0.35f), reflections: 0.35f);

        public int KeyframeCount => periodKeyframes != null ? periodKeyframes.Count : 0;
        public bool IsValid => KeyframeCount > 0;

        /// <summary>
        /// Sky at the START of period 'index'. Past the last keyframe returns End Of Day,
        /// so Dusk -> End Of Day blending needs no special case (same idea as DayCycleData).
        /// </summary>
        public SkyKeyframe GetAtStartOf(int index)
        {
            return index >= 0 && index < KeyframeCount ? periodKeyframes[index] : endOfDay;
        }
    }

    /// <summary>Sky tint/exposure, ambient gradient, fog and reflections at one moment.</summary>
    [Serializable]
    public struct SkyKeyframe
    {
        [Tooltip("Label only, to match the period in DayCycleData.")]
        public string label;

        [Header("Skybox (6 Sided material)")]
        [Tooltip("0.5 grey = the skybox's own colours. Warmer/darker tints colour the whole sky.")]
        [ColorUsage(false)] public Color skyTint;
        [Range(0f, 2f)] public float skyExposure;

        [Header("Ambient (light in the shade)")]
        [ColorUsage(false, true)] public Color ambientSky;      // from above
        [ColorUsage(false, true)] public Color ambientEquator;  // from the horizon
        [ColorUsage(false, true)] public Color ambientGround;   // from below

        [Header("Fog and reflections")]
        [ColorUsage(false)] public Color fogColour;
        [Range(0f, 1f)] public float reflectionIntensity;

        public SkyKeyframe(string label, Color skyTint, float skyExposure,
                           Color ambientSky, Color ambientEquator, Color ambientGround,
                           Color fog, float reflections)
        {
            this.label = label;
            this.skyTint = skyTint;
            this.skyExposure = skyExposure;
            this.ambientSky = ambientSky;
            this.ambientEquator = ambientEquator;
            this.ambientGround = ambientGround;
            fogColour = fog;
            reflectionIntensity = reflections;
        }

        public static SkyKeyframe Lerp(SkyKeyframe a, SkyKeyframe b, float t)
        {
            return new SkyKeyframe(a.label,
                Color.Lerp(a.skyTint, b.skyTint, t),
                Mathf.Lerp(a.skyExposure, b.skyExposure, t),
                Color.Lerp(a.ambientSky, b.ambientSky, t),
                Color.Lerp(a.ambientEquator, b.ambientEquator, t),
                Color.Lerp(a.ambientGround, b.ambientGround, t),
                Color.Lerp(a.fogColour, b.fogColour, t),
                Mathf.Lerp(a.reflectionIntensity, b.reflectionIntensity, t));
        }
    }
}