// TimeOfDayState.cs
// Location: Assets/Scripts/Core/TimeOfDayState.cs
//
// A small snapshot of the day clock: which day, which period, how far into it.
// It's the ONE shape the time travels in, everywhere it needs to go:
//   TimeOfDayManager  --GetState()-->  ResumeSpawnHandoff (pause, in memory)
//                                      GameSaveData      (save file, on disk)
//   ...and back again with TimeOfDayManager.SetTime(state).
//
// [Serializable] struct: JsonUtility can write it into the save file as-is,
// and as a value type it's copied (never shared), so nobody can change a
// snapshot after it was taken.

using System;

namespace RelaxingDrive.Core
{
    [Serializable]
    public struct TimeOfDayState
    {
        public int dayNumber;            // 1, 2, 3...
        public int periodIndex;          // 0 = Morning ... 3 = Dusk (order from DayCycleData)
        public float secondsIntoPeriod;  // real seconds into that period

        public TimeOfDayState(int day, int period, float seconds)
        {
            dayNumber = day;
            periodIndex = period;
            secondsIntoPeriod = seconds;
        }

        public override string ToString() => $"Day {dayNumber}, period {periodIndex}, {secondsIntoPeriod:0}s in";
    }
}