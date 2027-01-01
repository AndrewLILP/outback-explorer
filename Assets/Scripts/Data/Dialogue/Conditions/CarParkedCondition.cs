// CarParkedCondition.cs
// Location: Assets/Scripts/Data/Dialogue/CarParkedCondition.cs
//
// Met while the right car is parked at a ParkingSpot, e.g. the ute is outside
// Rilla's General Store.
//
// The car and the distance are set on the ParkingSpot in the scene, because an
// asset can't point at scene objects. This asset only holds the spot's id.
//
// "Has the player got out?" needs no check: NPCs can only be talked to on foot.
//
// Create via: Right-click > Create > Relaxing Drive > Dialogue > Conditions > Car Parked

using UnityEngine;
using RelaxingDrive.World; // ParkingSpot

namespace RelaxingDrive.Data
{
    [CreateAssetMenu(fileName = "Condition_CarParked", menuName = "Relaxing Drive/Dialogue/Conditions/Car Parked")]
    public class CarParkedCondition : DialogueCondition
    {
        [Tooltip("Must match the Spot Id on a ParkingSpot in the scene, e.g. rilla_store.")]
        [SerializeField] private string spotId = "";

        public override bool IsMet() => ParkingSpot.IsCarParkedAt(spotId.Trim());

        public override string SetupProblem
        {
            get
            {
                if (string.IsNullOrWhiteSpace(spotId)) return "has no Spot Id";
                return ParkingSpot.Exists(spotId.Trim())
                    ? null
                    : $"uses the Spot Id '{spotId}', but no ParkingSpot in the scene has that id";
            }
        }
    }
}