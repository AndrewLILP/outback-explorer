// AwardEarnedCondition.cs
// Location: Assets/Scripts/Data/Dialogue/AwardEarnedCondition.cs
//
// Met once an award has been earned, e.g. only after First Sighting.
// AwardManager works this out from the saved sightings, so it's still true
// after a quit and reload.
//
// Create via: Right-click > Create > Relaxing Drive > Dialogue > Conditions > Award Earned

using UnityEngine;
using RelaxingDrive.Animals; // AwardData, AwardManager

namespace RelaxingDrive.Data
{
    [CreateAssetMenu(fileName = "Condition_AwardEarned", menuName = "Relaxing Drive/Dialogue/Conditions/Award Earned")]
    public class AwardEarnedCondition : DialogueCondition
    {
        [Tooltip("The award that must be earned (an asset from Resources/Awards).")]
        [SerializeField] private AwardData award;

        public override bool IsMet()
        {
            AwardManager manager = AwardManager.Instance; // only null while the game is quitting
            return manager != null && manager.IsEarned(award);
        }

        public override string SetupProblem => award == null ? "has no Award assigned" : null;
    }
}
