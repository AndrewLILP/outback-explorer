// TimeOfDayManager.cs
// Location: Assets/Scripts/World/DayCycle/TimeOfDayManager.cs
//
// The day's CLOCK. Knows which period it is (Morning, Afternoon, Golden hour,
// Dusk), how far through it we are, and which day number it is. It does NOT
// touch any lights or UI - it just announces changes through events:
//
//   OnPeriodChanged(period, index) - a new period began (incl. Morning of a new day)
//   OnNewDayWarning(upcomingDay)   - near the end of Dusk: "A new day is dawning"
//   OnNewDay(dayNumber)            - Dusk finished; the day looped back to Morning
//   OnTimeSet(state)               - time was RESTORED (resume / save load), not played
//
// Listeners: SunLightController (the look), DayCycleUI (the text). Later:
// platypus tube at dusk, golden-hour awards, FuelPump "+15 minutes", etc.
// That's the Observer pattern - the clock never needs to know who's listening.
//
// SCENE-LIFETIME singleton (like AwardManager, NOT DontDestroyOnLoad), so
// "hold 1 = new game" gives a fresh Day 1 Morning automatically.
//
// UPDATED (28 Nov 2026, stage 2): the time now survives pause and quit.
// Changes are marked "NEW (time save)".
//   - Pause:  PauseFlowManager stores GetState() in ResumeSpawnHandoff;
//             Awake() below takes it back when the gameplay scene reloads.
//   - Save:   GameSaveManager writes GetState() to the save file and calls
//             SetTime() when it loads one.
//
// Time uses Time.deltaTime, so anything that sets Time.timeScale = 0
// (e.g. the planned photo mode) pauses the day for free.
//
// Setup: add to a "DayCycle" GameObject in the gameplay scene and drag a
// DayCycleData asset into the slot.

using System;
using UnityEngine;
using RelaxingDrive.Core;   // NEW (time save): TimeOfDayState, ResumeSpawnHandoff

namespace RelaxingDrive.World
{
    public class TimeOfDayManager : MonoBehaviour
    {
        public static TimeOfDayManager Instance { get; private set; }

        [Header("Data")]
        [Tooltip("The timeline asset. If empty: loads Resources/DayCycleData, else uses built-in defaults.")]
        [SerializeField] private DayCycleData dayCycleData;

        [Header("Testing")]
        [Tooltip("1 = real speed. 60 = one in-game minute per second. Dev keys can change this in Play mode.")]
        [Min(0f)]
        [SerializeField] private float timeMultiplier = 1f;

        [SerializeField] private bool showDebugLogs = true;

        // ---- Events (Observer pattern) --------------------------------------
        public event Action<DayPeriod, int> OnPeriodChanged;
        public event Action<int> OnNewDayWarning;
        public event Action<int> OnNewDay;
        public event Action<TimeOfDayState> OnTimeSet;   // NEW (time save)

        // ---- Current state ---------------------------------------------------
        public int DayNumber { get; private set; } = 1;
        public int PeriodIndex { get; private set; }
        public float SecondsIntoPeriod { get; private set; }

        public DayCycleData Data => dayCycleData;
        public DayPeriod CurrentPeriod => dayCycleData.GetPeriod(PeriodIndex);

        /// <summary>0 at the start of the current period, 1 at its end.</summary>
        public float PeriodProgress => Mathf.Clamp01(SecondsIntoPeriod / CurrentPeriod.DurationSeconds);

        public float SecondsLeftInPeriod => Mathf.Max(0f, CurrentPeriod.DurationSeconds - SecondsIntoPeriod);

        public bool IsLastPeriod => PeriodIndex == dayCycleData.PeriodCount - 1;

        public float TimeMultiplier
        {
            get => timeMultiplier;
            set => timeMultiplier = Mathf.Max(0f, value);
        }

        // True once "A new day is dawning" has been announced for today.
        private bool warningSent;

        #region Unity Lifecycle

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Debug.LogWarning("[TimeOfDayManager] A second TimeOfDayManager was found - removing this one.", this);
                Destroy(this);
                return;
            }
            Instance = this;

            ResolveData();

            // NEW (time save): coming back from the pause menu? Restore the time
            // in Awake (not Start) so nothing - e.g. an auto-save - can read the
            // default Day 1 Morning in between.
            if (ResumeSpawnHandoff.TryTakeTime(out TimeOfDayState resumed))
            {
                SetTime(resumed);
                Log($"Resumed from pause: {resumed}");
            }

            Log($"Ready - {dayCycleData.PeriodCount} periods, {dayCycleData.TotalDayMinutes:0.#} min day. Day {DayNumber}, {CurrentPeriod.DisplayName}.");
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            SecondsIntoPeriod += Time.deltaTime * timeMultiplier;

            CheckNewDayWarning();

            // 'while', not 'if': at a big test multiplier a single frame can
            // cover more than one period, and none should be skipped silently.
            while (SecondsIntoPeriod >= CurrentPeriod.DurationSeconds)
            {
                SecondsIntoPeriod -= CurrentPeriod.DurationSeconds;
                AdvancePeriod();
            }
        }

        #endregion

        #region Clock

        private void CheckNewDayWarning()
        {
            if (warningSent || !IsLastPeriod) return;
            if (SecondsLeftInPeriod > dayCycleData.NewDayWarningSeconds) return;

            warningSent = true;
            Log($"New day warning - Day {DayNumber + 1} begins in {SecondsLeftInPeriod:0}s");
            OnNewDayWarning?.Invoke(DayNumber + 1);
        }

        private void AdvancePeriod()
        {
            PeriodIndex++;

            if (PeriodIndex >= dayCycleData.PeriodCount)
            {
                // Dusk is over: loop to Morning. Discoveries etc. are untouched -
                // only the clock resets.
                PeriodIndex = 0;
                DayNumber++;
                warningSent = false;

                Log($"=== Day {DayNumber} dawns ===");
                OnNewDay?.Invoke(DayNumber);
            }

            Log($"Period: {CurrentPeriod.DisplayName} (Day {DayNumber})");
            OnPeriodChanged?.Invoke(CurrentPeriod, PeriodIndex);
        }

        /// <summary>
        /// Testing helper: jump to 'secondsBeforeEnd' before the current period ends.
        /// Never moves time backwards. In Dusk, the new-day warning then fires normally.
        /// </summary>
        public void JumpToNearEndOfPeriod(float secondsBeforeEnd)
        {
            float target = CurrentPeriod.DurationSeconds - Mathf.Max(0f, secondsBeforeEnd);
            SecondsIntoPeriod = Mathf.Max(SecondsIntoPeriod, target);
            Log($"Jumped to {SecondsLeftInPeriod:0}s before the end of {CurrentPeriod.DisplayName}");
        }

        #endregion

        #region Save / Restore  (NEW (time save))

        /// <summary>Snapshot of the clock, for the pause handoff and the save file.</summary>
        public TimeOfDayState GetState() => new TimeOfDayState(DayNumber, PeriodIndex, SecondsIntoPeriod);

        /// <summary>
        /// Put the clock at a saved time. Values are clamped, so a save made with a
        /// different DayCycleData (e.g. fewer periods after a playtest change) still loads.
        /// Fires OnTimeSet - NOT OnPeriodChanged/OnNewDay - because nothing was
        /// "played": listeners like awards shouldn't think golden hour just began.
        /// </summary>
        public void SetTime(TimeOfDayState state)
        {
            DayNumber = Mathf.Max(1, state.dayNumber);
            PeriodIndex = Mathf.Clamp(state.periodIndex, 0, dayCycleData.PeriodCount - 1);
            SecondsIntoPeriod = Mathf.Clamp(state.secondsIntoPeriod, 0f, CurrentPeriod.DurationSeconds - 0.01f);

            // If we land inside the warning window, Update() simply shows it again.
            warningSent = false;

            Log($"Time set: Day {DayNumber}, {CurrentPeriod.DisplayName}, {SecondsIntoPeriod:0}s in");
            OnTimeSet?.Invoke(GetState());
        }

        #endregion

        #region Setup

        // Data fallback (same spirit as the Inspector-reference rule): never fail
        // silently, and keep the game running with sensible defaults.
        private void ResolveData()
        {
            if (dayCycleData != null && dayCycleData.IsValid) return;

            dayCycleData = Resources.Load<DayCycleData>("DayCycleData");
            if (dayCycleData != null && dayCycleData.IsValid)
            {
                Debug.LogWarning("[TimeOfDayManager] Day Cycle Data slot was empty - loaded Resources/DayCycleData. " +
                                 "Drag it into the slot to silence this warning.", this);
                return;
            }

            // CreateInstance runs the field initialisers, so this is the 4 x 5 min default day.
            dayCycleData = ScriptableObject.CreateInstance<DayCycleData>();
            Debug.LogWarning("[TimeOfDayManager] No (valid) Day Cycle Data assigned - using built-in defaults. " +
                             "Create one via Create > Sunday Drive > Day Cycle Data.", this);
        }

        private void Log(string message)
        {
            if (showDebugLogs) Debug.Log($"[TimeOfDayManager] {message}");
        }

        #endregion
    }
}