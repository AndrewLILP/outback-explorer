// WaterRespawnZone.cs
// Location: Assets/Scripts/World/WaterRespawnZone.cs
//
// Our replacement for RCC_Teleporter. A trigger volume placed in a river,
// lake or the sea. When the PLAYER'S car touches it, it asks WaterRespawner
// to bring the car back gracefully (fade, message, last safe road spot).
//
// Single responsibility: this class only DETECTS "the player's car is in the
// water". Where the car goes and how it looks is WaterRespawner's job.
//
// Setup (for each water area):
//   1. Remove the RCC_Teleporter component (or the whole old teleporter object).
//   2. Add a Box Collider sized to the water, top face a little BELOW the
//      surface so the car visibly dips in first. Is Trigger = on (set for you).
//   3. Add this component. Respawner auto-finds the scene's WaterRespawner.
//   4. Optional: type a Message Override for this spot (e.g. "Lake Hume is
//      lovely, but not for driving.").

using UnityEngine;
using RelaxingDrive.Player;

namespace RelaxingDrive.World
{
    [RequireComponent(typeof(Collider))]
    public class WaterRespawnZone : MonoBehaviour
    {
        [Header("References (auto-found if left empty)")]
        [SerializeField] private WaterRespawner respawner;

        [Header("Message")]
        [Tooltip("Optional. Shown instead of the respawner's messages for THIS water area. Leave empty to use those.")]
        [SerializeField, TextArea(1, 3)] private string messageOverride = "";

        private void Awake()
        {
            if (respawner == null)
            {
                respawner = GetComponent<WaterRespawner>();
                if (respawner == null) respawner = FindFirstObjectByType<WaterRespawner>();

                if (respawner != null)
                    Debug.LogWarning($"[WaterRespawnZone] '{name}': 'respawner' slot was empty - using '{respawner.name}'.", this);
                else
                    Debug.LogWarning($"[WaterRespawnZone] '{name}': 'respawner' slot is empty and no WaterRespawner " +
                                     "was found in the scene - cars will just sink here!", this);
            }

            Collider zone = GetComponent<Collider>();
            if (!zone.isTrigger)
                Debug.LogWarning($"[WaterRespawnZone] '{name}': collider is not a trigger - the car will hit it like a wall.", this);
        }

        private void OnTriggerEnter(Collider other)
        {
            // Other triggers (zones, pickups) aren't the car's body.
            if (other.isTrigger) return;

            // The car has many colliders; any of them finds the controller on the root.
            RCC_CarControllerV4 car = other.GetComponentInParent<RCC_CarControllerV4>();
            if (car == null) return;

            // Only the car the player is using (not a parked collectable car later on).
            if (RCC_SceneManager.Instance == null || car != RCC_SceneManager.Instance.activePlayerVehicle) return;

            if (respawner != null) respawner.Respawn(car, messageOverride);
        }

#if UNITY_EDITOR
        // Runs when the component is first added - saves a setup step.
        private void Reset()
        {
            Collider zone = GetComponent<Collider>();
            if (zone != null) zone.isTrigger = true;
        }
#endif
    }
}