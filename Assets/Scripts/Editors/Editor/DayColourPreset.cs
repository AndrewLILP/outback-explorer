// DayColourPreset.cs
// Location: Assets/Editor/DayColourPreset.cs   (must be in a folder called "Editor")
//
// Fills your DayCycleData and SkyAmbientData assets with a recommended set of
// colours, so you don't have to type every value by hand.
//
// Use: top menu > Tools > Sunday Drive > Apply Recommended Day Colours
//
// - Only LIGHT and COLOUR values change. Period names and durations stay yours.
// - Undo with Ctrl+Z (or Edit > Undo) if you don't like the result.
// - Editor-only: nothing here goes into your builds.
//
// WHY SerializedObject? The fields on those assets are private. SerializedObject
// is how the Inspector itself edits them, and it gives us Undo for free.

using RelaxingDrive.World;
using UnityEditor;
using UnityEngine;

public static class DayColourPreset
{
    // ---- Sun, one row per period, in timeline order --------------------------

    private struct Sun
    {
        public float elevation, azimuth, intensity;
        public string colour;
        public Sun(float elevation, float azimuth, string colour, float intensity)
        {
            this.elevation = elevation;
            this.azimuth = azimuth;
            this.colour = colour;
            this.intensity = intensity;
        }
    }

    private static readonly Sun[] Suns =
    {
        new Sun(20f, -80f, "#FFE6C4", 1.25f),   // Morning: soft cream
        new Sun(50f,   0f, "#FFF6E8", 1.35f),   // Arvo: nearly white
        new Sun(20f,  60f, "#FFC680", 1.50f),   // Golden hour: pale gold
        new Sun(10f,  80f, "#FFA070", 1.10f),   // Dusk: soft apricot
    };

    private static readonly Sun EndSun = new Sun(4f, 90f, "#A08CB0", 0.40f);

    // ---- Sky, ambient and fog, same order -------------------------------------

    private struct Sky
    {
        public string tint, sky, equator, ground, fog;
        public float exposure, reflections;
        public Sky(string tint, float exposure, string sky, string equator, string ground, string fog, float reflections)
        {
            this.tint = tint;
            this.exposure = exposure;
            this.sky = sky;
            this.equator = equator;
            this.ground = ground;
            this.fog = fog;
            this.reflections = reflections;
        }
    }

    private static readonly Sky[] Skies =
    {
        //       tint     exposure  above      horizon    below      fog       reflections
        new Sky("#88827C", 1.05f, "#AEBFD9", "#B5AA9C", "#5A5448", "#D3DCE0", 1.0f),   // Morning
        new Sky("#808080", 1.10f, "#B3C3DE", "#A6A69F", "#5C564A", "#CFDDE6", 1.0f),   // Arvo
        new Sky("#A08468", 1.05f, "#8FA0C4", "#C29B78", "#5A4A3A", "#F0D2A4", 0.9f),   // Golden hour
        new Sky("#947882", 0.80f, "#6F78A3", "#A07A7C", "#453C40", "#CDA1A0", 0.7f),   // Dusk
    };

    private static readonly Sky EndSky =
        new Sky("#5C587A", 0.45f, "#464E75", "#5C4C62", "#25222B", "#6B607D", 0.4f);

    // ---- Menu -------------------------------------------------------------------

    [MenuItem("Tools/Sunday Drive/Apply Recommended Day Colours")]
    private static void Apply()
    {
        // Prefer the assets the open scene actually uses.
        var clock = Object.FindFirstObjectByType<TimeOfDayManager>(FindObjectsInactive.Include);
        var skyController = Object.FindFirstObjectByType<SkyAmbientController>(FindObjectsInactive.Include);

        var dayData = FindData<DayCycleData>(clock, "dayCycleData");
        var skyData = FindData<SkyAmbientData>(skyController, "skyData");

        // One Undo step for both assets.
        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Apply Recommended Day Colours");
        int undoGroup = Undo.GetCurrentGroup();

        if (dayData != null) ApplySun(dayData);
        if (skyData != null) ApplySky(skyData);

        Undo.CollapseUndoOperations(undoGroup);
        AssetDatabase.SaveAssets();
    }

    private static void ApplySun(DayCycleData data)
    {
        var so = new SerializedObject(data);
        SerializedProperty periods = so.FindProperty("periods");
        if (!HasExpectedCount(periods, Suns.Length, data)) return;

        for (int i = 0; i < Suns.Length; i++)
            WriteSun(periods.GetArrayElementAtIndex(i).FindPropertyRelative("light"), Suns[i]);

        WriteSun(so.FindProperty("endOfDayLight"), EndSun);
        so.ApplyModifiedProperties();
        Debug.Log($"[DayColourPreset] Sun values applied to '{data.name}'.", data);
    }

    private static void ApplySky(SkyAmbientData data)
    {
        var so = new SerializedObject(data);
        SerializedProperty keys = so.FindProperty("periodKeyframes");
        if (!HasExpectedCount(keys, Skies.Length, data)) return;

        for (int i = 0; i < Skies.Length; i++)
            WriteSky(keys.GetArrayElementAtIndex(i), Skies[i]);

        WriteSky(so.FindProperty("endOfDay"), EndSky);
        so.ApplyModifiedProperties();
        Debug.Log($"[DayColourPreset] Sky, ambient and fog values applied to '{data.name}'.", data);
    }

    private static void WriteSun(SerializedProperty light, Sun sun)
    {
        light.FindPropertyRelative("sunElevation").floatValue = sun.elevation;
        light.FindPropertyRelative("sunAzimuth").floatValue = sun.azimuth;
        light.FindPropertyRelative("colour").colorValue = Hex(sun.colour);
        light.FindPropertyRelative("intensity").floatValue = sun.intensity;
    }

    private static void WriteSky(SerializedProperty key, Sky sky)
    {
        key.FindPropertyRelative("skyTint").colorValue = Hex(sky.tint);
        key.FindPropertyRelative("skyExposure").floatValue = sky.exposure;
        key.FindPropertyRelative("ambientSky").colorValue = Hex(sky.sky);
        key.FindPropertyRelative("ambientEquator").colorValue = Hex(sky.equator);
        key.FindPropertyRelative("ambientGround").colorValue = Hex(sky.ground);
        key.FindPropertyRelative("fogColour").colorValue = Hex(sky.fog);
        key.FindPropertyRelative("reflectionIntensity").floatValue = sky.reflections;
    }

    // ---- Helpers ----------------------------------------------------------------

    /// <summary>The asset in the component's slot; otherwise the only one in the project.</summary>
    private static T FindData<T>(Component owner, string slotName) where T : ScriptableObject
    {
        if (owner != null)
        {
            var assigned = new SerializedObject(owner).FindProperty(slotName)?.objectReferenceValue as T;

            // In Play mode the slot can hold temporary built-in defaults, not a saved asset.
            if (assigned != null && AssetDatabase.Contains(assigned)) return assigned;
        }

        string[] guids = AssetDatabase.FindAssets("t:" + typeof(T).Name);
        if (guids.Length == 1)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[0]);
            Debug.LogWarning($"[DayColourPreset] Slot '{slotName}' is empty in the open scene - using the only asset found: {path}. " +
                             "Drag it into the slot so the game uses it.");
            return AssetDatabase.LoadAssetAtPath<T>(path);
        }

        Debug.LogWarning($"[DayColourPreset] Skipped {typeof(T).Name}: slot '{slotName}' is empty and the project has " +
                         $"{guids.Length} of these assets. Create or drag one into the slot, then run this again.");
        return null;
    }

    private static bool HasExpectedCount(SerializedProperty list, int expected, Object asset)
    {
        if (list != null && list.arraySize == expected) return true;

        Debug.LogWarning($"[DayColourPreset] '{asset.name}' needs exactly {expected} entries " +
                         "(Morning, Arvo, Golden hour, Dusk) - nothing changed on it.", asset);
        return false;
    }

    private static Color Hex(string hex)
    {
        if (ColorUtility.TryParseHtmlString(hex, out Color colour)) return colour;
        Debug.LogWarning($"[DayColourPreset] '{hex}' isn't a valid colour - using white.");
        return Color.white;
    }
}