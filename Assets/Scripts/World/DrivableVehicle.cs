// DrivableVehicle.cs
// Location: Assets/Scripts/World/DrivableVehicle.cs
//
// NEW (20 Dec 2026, car swap): marks a car the player can walk up to and drive.
//
// Setup: add to the ROOT of any parked car, next to RCC_CarControllerV4 and
// RCCVehicleAdapter. Type a Display Name (e.g. "Pickup") for the prompt.
// The starting muscle car doesn't need it in its prefab - PlayerStateManager
// adds one at runtime, so the player can always walk back to it.
//
// What it does:
//   1. Keeps a static list of every drivable car, so OnFootState can ask
//      "which car is in reach?" without holding a reference to each one.
//      (Same pattern as RiverLaunchPoint / BalloonLaunchPoint / CollectiblePickup.)
//   2. Parks itself at scene start: no player control, engine off, handbrake
//      on, then physics frozen once the car has settled onto its wheels.
//      A frozen (kinematic) car costs almost nothing - good for the Steam Deck.
//   3. Supplies the prompt text: "Drive Pickup", or "Enter Car" with no name.
//
// Single responsibility: being a parked, drivable car. Actually SWAPPING the
// player into it is PlayerStateManager's job.

using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using RelaxingDrive.Player;

namespace RelaxingDrive.World
{
    [DisallowMultipleComponent]
    public class DrivableVehicle : MonoBehaviour
    {
        // Every drivable car currently enabled in the scene.
        private static readonly List<DrivableVehicle> all = new List<DrivableVehicle>();

        [Header("Prompt")]
        [Tooltip("Shown as \"Drive <name>\" (e.g. Pickup). Leave empty to show \"Enter Car\".")]
        [SerializeField] private string displayName = "";

        [Header("Reach")]
        [Tooltip("How close (metres, measured to the car's pivot) the player must be to get in. " +
                 "5 suits the Pickup/Truck footprint (same value OnFootState used before).")]
        [SerializeField, Min(1f)] private float interactionRange = 5f;

        [Header("Parking")]
        [Tooltip("Seconds a parked car is given to settle onto its wheels before its physics are frozen.")]
        [SerializeField, Min(0f)] private float settleSeconds = 1f;

        [Header("Debug")]
        [SerializeField] private bool showDebugLogs = true;

        private IVehicleController vehicle;
        private Rigidbody body;

        /// <summary>Prompt text for OnFootState (InteractionPromptUI adds the E / A keycap).</summary>
        public string PromptText => string.IsNullOrWhiteSpace(displayName) ? "Enter Car" : $"Drive {displayName}";

        /// <summary>The adapter on this car (e.g. RCCVehicleAdapter). Null if missing.</summary>
        public IVehicleController Vehicle => vehicle;

        private void Awake()
        {
            // Interfaces can't be dragged into an Inspector slot, so this is always
            // found automatically - and we say so loudly if it's missing.
            vehicle = GetComponent<IVehicleController>();
            if (vehicle == null)
                Debug.LogWarning($"[DrivableVehicle] '{name}' has no IVehicleController " +
                                 "(add RCCVehicleAdapter) - it can't be driven.", this);

            body = GetComponent<Rigidbody>();
        }

        private void OnEnable()
        {
            if (!all.Contains(this)) all.Add(this);
        }

        private void OnDisable()
        {
            all.Remove(this);
        }

        // Start can be a coroutine: Unity runs it over several frames for us.
        private IEnumerator Start()
        {
            // The car the player is already in (the spawned muscle car, which gets
            // this component added at runtime) is left exactly as it is.
            if (IsActiveCar()) yield break;

            // Control + engine off THIS frame. This matters: RCC announces every
            // switched-on car as "the player's car" at the end of its first frame.
            // SetCanControl(false) on RCCVehicleAdapter sets externalController,
            // which RCC checks before announcing - so the Pickup can never steal
            // the player away from the muscle car at scene start.
            vehicle?.SetCanControl(false);

            // Only the car being driven carries the Player tag.
            if (CompareTag("Player"))
            {
                tag = "Untagged";
                Log("Parked car was tagged Player - untagged (only the car being driven keeps it)");
            }

            // Let it drop onto its wheels, then freeze it.
            if (settleSeconds > 0f) yield return new WaitForSeconds(settleSeconds);

            // The player may already have jumped in during that second.
            if (IsActiveCar() || body == null) yield break;

            // Zero velocity BEFORE going kinematic - Unity warns about setting
            // velocity on a kinematic body.
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.isKinematic = true;

            Log("Parked and frozen");
        }

        private bool IsActiveCar()
        {
            PlayerStateManager psm = PlayerStateManager.Instance;
            return psm != null && psm.CarGameObject == gameObject;
        }

        /// <summary>
        /// The nearest drivable car within its own reach of a point, or null.
        /// Called every frame by OnFootState - a handful of cars makes this cheap.
        /// </summary>
        public static DrivableVehicle FindInRange(Vector3 position)
        {
            DrivableVehicle best = null;
            float bestSqr = float.MaxValue;

            for (int i = 0; i < all.Count; i++)
            {
                DrivableVehicle v = all[i];
                if (v == null || v.vehicle == null) continue;

                float sqr = (v.transform.position - position).sqrMagnitude;
                if (sqr > v.interactionRange * v.interactionRange) continue;

                if (sqr < bestSqr)
                {
                    bestSqr = sqr;
                    best = v;
                }
            }

            return best;
        }

        private void Log(string message)
        {
            if (showDebugLogs) Debug.Log($"[DrivableVehicle] {name}: {message}", this);
        }

        // Scene view: the reach circle, so it's easy to see where "Drive" will show.
        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.3f, 0.7f, 1f, 0.8f);
            Gizmos.DrawWireSphere(transform.position, interactionRange);
        }
    }
}