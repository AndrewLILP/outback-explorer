// ParkingSpot.cs
// Location: Assets/Scripts/World/ParkingSpot.cs
//
// Marks a place where a particular car can be brought, e.g. the ute outside
// Rilla's General Store. It answers one question: "is that car here right now?"
//
// Why a marker in the scene, and not the distance to Rilla herself?
//   - She stands inside the store. A marker outside sits where the car should
//     actually go, so the circle can be small and still easy to park in.
//   - ScriptableObject assets (like dialogue conditions) can't point at objects in
//     a scene. The marker CAN point at the car, and the condition finds the marker
//     by its Spot Id.
//
// It only measures distance - no trigger collider, no physics, nothing per frame.
// The answer is worked out when somebody asks.
//
// Other cars nearby don't matter. Only THIS spot's car is measured, so the muscle
// car can sit in the circle too: it neither counts nor gets in the way. When a second
// car has to come home to the same store (e.g. Murray's truck), add a second
// ParkingSpot with its own Spot Id. Their circles can overlap.
//
// UPDATED (31 Dec 2026): changes marked "NEW (prefab check)".
//   - Dragging the car in from the PROJECT window fills the slot with the prefab,
//     which never moves, so the car would never be "here". That's now detected:
//     it warns and uses the car in the scene instead.
//   - The printout also lists every other car inside the circle.
//
// Setup: empty GameObject where the car should be parked, add this component,
// type a Spot Id and drag the car in. Select it to see the circle in the Scene view.

using System.Collections.Generic;
using UnityEngine;

namespace RelaxingDrive.World
{
    public class ParkingSpot : MonoBehaviour
    {
        // Every spot currently enabled in the scene (same pattern as DrivableVehicle).
        private static readonly List<ParkingSpot> all = new List<ParkingSpot>();

        [Tooltip("The name conditions use to find this spot, e.g. rilla_store.")]
        [SerializeField] private string spotId = "";

        [Tooltip("The car that belongs here, dragged in from the scene.")]
        [SerializeField] private DrivableVehicle car;

        [Tooltip("Only used if the Car slot is empty: the car's object name in the Hierarchy.")]
        [SerializeField] private string fallbackCarName = "Pickup";

        [Tooltip("How close (metres, to the car's pivot) counts as parked here. Height is ignored.")]
        [SerializeField, Min(1f)] private float radius = 12f;

        public string SpotId => spotId.Trim();
        public DrivableVehicle Car => car;

        /// <summary>Metres from this marker to the car, ignoring height. Infinity if there's no car.</summary>
        public float DistanceToCar => car != null ? FlatDistance(car) : float.PositiveInfinity;

        public bool IsCarHere => DistanceToCar <= radius;

        private void Awake()
        {
            if (string.IsNullOrWhiteSpace(spotId))
                Debug.LogWarning($"[ParkingSpot] '{name}' has no Spot Id - no condition can find it.", this);

            // NEW (prefab check): objects in a scene belong to a valid scene, prefabs don't.
            if (car != null && !car.gameObject.scene.IsValid())
            {
                Debug.LogWarning($"[ParkingSpot] '{name}': 'Car' is the PREFAB '{car.name}' from the Project window, " +
                                 "not the car in the scene. Drag it in from the Hierarchy instead.", this);
                fallbackCarName = car.name;
                car = null;
            }

            if (car == null) FindCar();
        }

        private void OnEnable() => all.Add(this);
        private void OnDisable() => all.Remove(this);

        /// <summary>
        /// Empty slot: this GameObject first, then the scene. The scene search goes by
        /// NAME, because "the first car found" could easily be the wrong car.
        /// </summary>
        private void FindCar()
        {
            car = GetComponent<DrivableVehicle>();

            if (car == null)
            {
                foreach (DrivableVehicle vehicle in FindObjectsByType<DrivableVehicle>(FindObjectsSortMode.None))
                {
                    if (vehicle.name != fallbackCarName) continue;
                    car = vehicle;
                    break;
                }
            }

            Debug.LogWarning(car != null
                ? $"[ParkingSpot] '{name}': 'Car' slot had no scene car - using '{car.name}'. Drag it in to silence this warning."
                : $"[ParkingSpot] '{name}': 'Car' slot has no scene car and no DrivableVehicle named '{fallbackCarName}' was found - " +
                  "no car can be parked here.", this);
        }

        private float FlatDistance(DrivableVehicle vehicle)
        {
            Vector3 offset = vehicle.transform.position - transform.position;
            offset.y = 0f; // a sloped driveway shouldn't matter
            return offset.magnitude;
        }

        #region Lookup by id

        public static bool Exists(string id)
        {
            foreach (ParkingSpot spot in all)
                if (spot.SpotId == id) return true;
            return false;
        }

        /// <summary>Is the right car parked at the spot with this id?</summary>
        public static bool IsCarParkedAt(string id)
        {
            foreach (ParkingSpot spot in all)
                if (spot.SpotId == id && spot.IsCarHere) return true;
            return false;
        }

        #endregion

        /// <summary>One-line report for the Console: this car, plus any others in the circle.</summary>
        public string Describe()
        {
            var others = new List<string>();
            foreach (DrivableVehicle vehicle in FindObjectsByType<DrivableVehicle>(FindObjectsSortMode.None))
                if (vehicle != car && FlatDistance(vehicle) <= radius) others.Add(vehicle.name);

            return $"{(car != null ? car.name : "no car")} is {DistanceToCar:0.0} m from '{name}' (radius {radius:0.0} m) - " +
                   $"{(IsCarHere ? "PARKED HERE" : "not here")}. Other cars in the circle: " +
                   $"{(others.Count > 0 ? string.Join(", ", others) : "none")}";
        }

        // Right-click the component header during Play to tune the radius.
        [ContextMenu("Print Distance To Car")]
        private void PrintDistance() => Debug.Log($"[ParkingSpot] {Describe()}", this);

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.4f, 1f, 0.5f, 0.8f);
            Gizmos.DrawWireSphere(transform.position, radius);
        }
    }
}