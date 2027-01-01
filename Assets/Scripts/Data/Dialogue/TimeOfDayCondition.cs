// TimeOfDayCondition.cs
// Location: Assets/Scripts/Data/Dialogue/TimeOfDayCondition.cs
//
// Met while the day is in one of the listed periods, e.g. only at golden hour.
//
// Periods are matched by the Display Name in the DayCycleData asset (capitals
// don't matter). If you rename a period there, rename it here too - a name that
// doesn't match any period logs a warning when the scene starts.
//
// Only checked when a conversation is offered and started. If golden hour ends
// halfway through, the conversation still finishes.
//
// Create via: Right-click > Create > Relaxing Drive > Dialogue > Conditions > Time Of Day

using System;
using System.Collections.Generic;
using UnityEngine;
using RelaxingDrive.World; // TimeOfDayManager, DayCycleData

namespace RelaxingDrive.Data
{
    [CreateAssetMenu(fileName = "Condition_TimeOfDay", menuName = "Relaxing Drive/Dialogue/Conditions/Time Of Day")]
    public class TimeOfDayCondition : DialogueCondition
    {
        [Tooltip("Met during ANY of these periods. Use the names from the Day Cycle Data asset, " +
                 "e.g. Morning, Afternoon, Golden hour, Dusk.")]
        [SerializeField] private List<string> periodNames = new List<string> { "Golden hour" };

        public override bool IsMet()
        {
            TimeOfDayManager clock = TimeOfDayManager.Instance;
            if (clock == null) return false;

            string current = clock.CurrentPeriod.DisplayName;
            foreach (string periodName in periodNames)
                if (SameName(periodName, current)) return true;
            return false;
        }

        public override string SetupProblem
        {
            get
            {
                if (periodNames.Count == 0) return "has no Period Names";

                TimeOfDayManager clock = TimeOfDayManager.Instance;
                if (clock == null) return "needs a TimeOfDayManager in the scene";

                foreach (string periodName in periodNames)
                {
                    bool found = false;
                    var available = new List<string>();
                    for (int i = 0; i < clock.Data.PeriodCount; i++)
                    {
                        string name = clock.Data.GetPeriod(i).DisplayName;
                        available.Add(name);
                        if (SameName(periodName, name)) found = true;
                    }

                    if (!found)
                        return $"uses the period '{periodName}', which doesn't exist. Periods are: {string.Join(", ", available)}";
                }
                return null;
            }
        }

        private static bool SameName(string a, string b) =>
            a != null && b != null && string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);
    }
}
