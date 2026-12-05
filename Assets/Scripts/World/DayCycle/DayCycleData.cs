// DayCycleData.cs
// Location: Assets/Scripts/World/DayCycle/DayCycleData.cs
//
// The day's TIMELINE and LOOK, as a data asset (ScriptableObject).
// Morning -> Afternoon -> Golden hour -> Dusk, each with a length in minutes
// and the sun's lighting at the START of that period.
//
// WHY A SCRIPTABLEOBJECT?
// Playtesting will change these numbers a lot. Keeping them in an asset means
// you tune the day in the Inspector (even during Play mode) without touching
// code - and you could keep several assets (e.g. "Demo_20min", "Full_3hr")
// and swap them. That's the Open/Closed idea: new timelines = new data, not
// code edits.
//
// HOW BLENDING WORKS
// Each period stores the light at its START. During a period, the sun blends
// from this period's light to the NEXT period's light. Dusk has no "next", so
// it blends to End Of Day Light (the last glow before the new day dawns).
//
// Create one: Project window > right-click > Create > Sunday Drive > Day Cycle Data.
// The defaults below are a usable starting point (4 x 5 minutes = 20-minute day).
//
// This file also holds two tiny data types, DayPeriod and LightKeyframe,
// because they only exist to be stored inside this asset.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace RelaxingDrive.World
{
    [CreateAssetMenu(fileName = "DayCycleData", menuName = "Sunday Drive/Day Cycle Data")]
    public class DayCycleData : ScriptableObject
    {
        [Header("Timeline (in order)")]
        [Tooltip("Played top to bottom, then the day loops back to the first period.")]
        [SerializeField] private List<DayPeriod> periods = new List<DayPeriod>
        {
            //                 name           mins  elevation azimuth  colour (warm white -> gold -> rose)        intensity
            new DayPeriod("Morning",      5f, new LightKeyframe(15f, -80f, new Color(1.00f, 0.86f, 0.72f), 1.00f)),
            new DayPeriod("Afternoon",    5f, new LightKeyframe(55f,   0f, new Color(1.00f, 0.97f, 0.92f), 1.30f)),
            new DayPeriod("Golden hour",  5f, new LightKeyframe(18f,  60f, new Color(1.00f, 0.74f, 0.42f), 1.15f)),
            new DayPeriod("Dusk",         5f, new LightKeyframe( 6f,  80f, new Color(0.95f, 0.52f, 0.36f), 0.65f)),
        };

        [Header("End of day")]
        [Tooltip("The light Dusk blends towards. The new day then fades back to Morning's light.")]
        [SerializeField] private LightKeyframe endOfDayLight =
            new LightKeyframe(1f, 90f, new Color(0.60f, 0.42f, 0.50f), 0.30f);

        [Tooltip("Seconds before the end of the last period to show 'A new day is dawning'.")]
        [Min(0f)]
        [SerializeField] private float newDayWarningSeconds = 20f;

        [Tooltip("Seconds the sun takes to fade from End Of Day Light back to Morning.")]
        [Min(0.1f)]
        [SerializeField] private float dawnTransitionSeconds = 4f;

        // ---- Read-only access for other scripts ----------------------------

        public int PeriodCount => periods != null ? periods.Count : 0;
        public bool IsValid => PeriodCount > 0;
        public float NewDayWarningSeconds => newDayWarningSeconds;
        public float DawnTransitionSeconds => dawnTransitionSeconds;

        public DayPeriod GetPeriod(int index) => periods[Mathf.Clamp(index, 0, PeriodCount - 1)];

        /// <summary>
        /// Light at the START of period 'index'. One past the last period
        /// returns End Of Day Light, so blending code never needs a special case.
        /// </summary>
        public LightKeyframe GetLightAtStartOf(int index)
        {
            return index >= 0 && index < PeriodCount ? periods[index].Light : endOfDayLight;
        }

        /// <summary>Whole day length in minutes (handy for logs and future UI).</summary>
        public float TotalDayMinutes
        {
            get
            {
                float total = 0f;
                for (int i = 0; i < PeriodCount; i++) total += periods[i].DurationMinutes;
                return total;
            }
        }
    }

    /// <summary>One stretch of the day, e.g. "Golden hour" for 5 minutes.</summary>
    [Serializable]
    public class DayPeriod
    {
        [SerializeField] private string displayName = "Period";

        [Tooltip("Real-world minutes this period lasts. Tune this after playtests.")]
        [Min(0.1f)]
        [SerializeField] private float durationMinutes = 5f;

        [Tooltip("The sun's lighting at the START of this period.")]
        [SerializeField] private LightKeyframe light;

        public string DisplayName => displayName;
        public float DurationMinutes => durationMinutes;
        public float DurationSeconds => Mathf.Max(0.1f, durationMinutes) * 60f;
        public LightKeyframe Light => light;

        public DayPeriod() { }   // Unity's serializer needs a parameterless constructor

        public DayPeriod(string name, float minutes, LightKeyframe startLight)
        {
            displayName = name;
            durationMinutes = minutes;
            light = startLight;
        }
    }

    /// <summary>
    /// A snapshot of the sun: where it is in the sky, its colour and brightness.
    /// A struct (value type) because it's small data that gets copied and blended.
    /// </summary>
    [Serializable]
    public struct LightKeyframe
    {
        [Tooltip("Height above the horizon in degrees. 0 = horizon, 90 = straight overhead.")]
        [Range(-10f, 90f)]
        public float sunElevation;

        [Tooltip("Compass direction in degrees (Y rotation of the light). Morning and dusk should be roughly opposite.")]
        [Range(-180f, 180f)]
        public float sunAzimuth;

        [ColorUsage(false)]
        public Color colour;

        [Min(0f)]
        public float intensity;

        public LightKeyframe(float elevation, float azimuth, Color lightColour, float lightIntensity)
        {
            sunElevation = elevation;
            sunAzimuth = azimuth;
            colour = lightColour;
            intensity = lightIntensity;
        }

        /// <summary>Blend two keyframes. t = 0 gives 'a', t = 1 gives 'b'.</summary>
        public static LightKeyframe Lerp(LightKeyframe a, LightKeyframe b, float t)
        {
            // Plain Lerp (not LerpAngle) on azimuth on purpose: the sun should sweep
            // the long way across the sky, east to west, never take a "shortcut".
            return new LightKeyframe(
                Mathf.Lerp(a.sunElevation, b.sunElevation, t),
                Mathf.Lerp(a.sunAzimuth, b.sunAzimuth, t),
                Color.Lerp(a.colour, b.colour, t),
                Mathf.Lerp(a.intensity, b.intensity, t));
        }
    }
}