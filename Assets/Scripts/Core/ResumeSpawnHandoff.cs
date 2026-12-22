// ResumeSpawnHandoff.cs
// Location: Assets/Scripts/Core/ResumeSpawnHandoff.cs
//
// Carries the car's position from the gameplay scene, through PauseMenuScene,
// and back into the gameplay scene when the player resumes.
//
// WHY A STATIC CLASS?
// Pausing REPLACES the gameplay scene (see PauseFlowManager), so every
// MonoBehaviour in it is destroyed. A static class isn't attached to any scene,
// so it lives for the whole app session - exactly the lifetime this needs.
// It is NOT written to disk; it's a short-lived "note passed between scenes".
// (Saving position to the save file is a separate job for GameSaveManager.)
//
// UPDATED (28 Nov 2026): also carries the time of day (stage 2 of the day
// cycle). Changes are marked "NEW (time save)".
//   - The time is kept SEPARATE from the car position: the player keeps their
//     time whichever Resume button they pick, including "Return to start position".
//   - Clear()    = forget the car position only (unchanged behaviour).
//   - ClearAll() = forget position AND time (New Game, every Play in the Editor).
//   - While the pause menu is open there is no TimeOfDayManager, so
//     GameSaveManager reads PeekTime() to save the time from here.
//
// UPDATED (20 Dec 2026, car swap): changes marked "NEW (swap)".
//   - Also carries WHICH car the player was in (its scene object name, e.g.
//     "Pickup"), plus where the starting muscle car was parked. Empty name =
//     the player was in the starting car (old behaviour).
//   - Capture() resets these, so ResumeSpawnController only has to call
//     CaptureVehicle() when the player is in a different car.
//
// This class only HOLDS data. ResumeSpawnController (gameplay scene) captures
// and applies it; PauseMenuSceneController sets the player's choice.

using UnityEngine;

namespace RelaxingDrive.Core
{
    /// <summary>Where the player wants to continue from after the pause menu.</summary>
    public enum ResumeSpawnMode
    {
        CurrentPosition,   // put the car back where it was when they paused
        StartPosition      // leave the scene's normal start spawn alone
    }

    public static class ResumeSpawnHandoff
    {
        public static bool HasSnapshot { get; private set; }
        public static Vector3 Position { get; private set; }
        public static Quaternion Rotation { get; private set; }

        // Speed limit state at the moment of pausing. Gates toggle the limit as
        // the player drives past them; a fresh scene load would reset it to the
        // spawn default, which is wrong if they paused out on the highway.
        public static bool SpeedLimitEnabled { get; private set; }
        public static float SpeedLimitKmh { get; private set; }

        // NEW (swap): the car the player was in. Empty = the starting (spawned) car.
        public static string VehicleName { get; private set; } = "";

        // NEW (swap): where the starting car was parked while the player drove another one.
        public static bool HasStartingCarPose { get; private set; }
        public static Vector3 StartingCarPosition { get; private set; }
        public static Quaternion StartingCarRotation { get; private set; }

        public static ResumeSpawnMode Mode { get; private set; } = ResumeSpawnMode.StartPosition;

        /// <summary>True when the next gameplay load should move the car back.</summary>
        public static bool ShouldRestore => HasSnapshot && Mode == ResumeSpawnMode.CurrentPosition;

        /// <summary>Called on pause. Defaults to "where I left off" - the cosy choice.</summary>
        public static void Capture(Vector3 position, Quaternion rotation, bool limitEnabled, float limitKmh)
        {
            Position = position;
            Rotation = rotation;
            SpeedLimitEnabled = limitEnabled;
            SpeedLimitKmh = limitKmh;
            HasSnapshot = true;
            Mode = ResumeSpawnMode.CurrentPosition;

            ClearVehicle(); // NEW (swap): assume the starting car unless told otherwise
        }

        /// <summary>
        /// NEW (swap): call AFTER Capture() when the player is in a car other than
        /// the starting one. startingCarPosition/Rotation = where the starting car is parked.
        /// </summary>
        public static void CaptureVehicle(string vehicleName, Vector3 startingCarPosition, Quaternion startingCarRotation)
        {
            VehicleName = vehicleName ?? "";
            StartingCarPosition = startingCarPosition;
            StartingCarRotation = startingCarRotation;
            HasStartingCarPose = true;
        }

        /// <summary>Called by the pause menu when the player picks an option.</summary>
        public static void SetMode(ResumeSpawnMode mode) => Mode = mode;

        /// <summary>Forget the car snapshot (after it's used). Keeps the time of day.</summary>
        public static void Clear()
        {
            HasSnapshot = false;
            Mode = ResumeSpawnMode.StartPosition;
            ClearVehicle(); // NEW (swap)
        }

        // NEW (swap)
        private static void ClearVehicle()
        {
            VehicleName = "";
            HasStartingCarPose = false;
        }

        // ===== NEW (time save) =================================================

        public static bool HasTimeSnapshot { get; private set; }
        private static TimeOfDayState timeSnapshot;

        /// <summary>Store the clock: on pause, or when a save loads before the clock exists.</summary>
        public static void CaptureTime(TimeOfDayState state)
        {
            timeSnapshot = state;
            HasTimeSnapshot = true;
        }

        /// <summary>Read the stored time WITHOUT removing it (used to save from the pause menu).</summary>
        public static bool PeekTime(out TimeOfDayState state)
        {
            state = timeSnapshot;
            return HasTimeSnapshot;
        }

        /// <summary>Read the stored time AND remove it, so it can only be applied once.</summary>
        public static bool TryTakeTime(out TimeOfDayState state)
        {
            state = timeSnapshot;
            bool had = HasTimeSnapshot;
            HasTimeSnapshot = false;
            return had;
        }

        /// <summary>Forget everything - position and time. Used for New Game.</summary>
        public static void ClearAll()
        {
            Clear();
            HasTimeSnapshot = false;
        }

        // ===== END NEW =========================================================

        // Statics survive between Play sessions in the Editor if "Enter Play Mode
        // Options" has domain reload turned off. This resets them on every Play,
        // so an old snapshot can never leak into a new test run.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay() => ClearAll();   // CHANGED (time save): was Clear()
    }
}