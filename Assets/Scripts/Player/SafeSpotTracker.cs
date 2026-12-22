// SafeSpotTracker.cs
// Location: Assets/Scripts/Player/SafeSpotTracker.cs
//
// Remembers where the car has recently been on solid ground ("breadcrumbs"),
// so WaterRespawner can put it back a few seconds before it went into the
// water - instead of at the far-away scene start like RCC_Teleporter did.
//
// How it works:
//   - Every sampleInterval seconds while DRIVING, check the car is upright and
//     has ground (on Ground Layers) just below it. If so, store its position
//     and heading.
//   - A sample closer than minSpacing to the last one is skipped, so a parked
//     or crawling car doesn't fill the list with the same spot.
//   - TryTakeSafeSpot() hands back the newest sample that is at least
//     secondsBack old. The very latest samples are often the river bank you
//     were already sliding down, so we deliberately skip them.
//
// UPDATED (20 Dec 2026 - car swap): change marked "NEW (swap)".
//   - When the player's car changes, the old car's breadcrumbs are forgotten.
//     Otherwise driving the Pickup into a river could send it back to wherever
//     the muscle car was last driven - possibly the other side of the map.
//
// Single responsibility: this class only RECORDS and ANSWERS. It never moves
// the car - WaterRespawner does that.
//
// Setup: add to the same GameObject as WaterRespawner (e.g. "WaterRespawn").
// Tip: if your roads are on their own layer, set Ground Layers to only that
//      layer and the car will only ever come back onto a road.

using System.Collections.Generic;
using UnityEngine;

namespace RelaxingDrive.Player
{
    public class SafeSpotTracker : MonoBehaviour
    {
        // One breadcrumb. A struct is fine here - small, copied by value, no garbage.
        private struct Sample
        {
            public Vector3 Position;
            public float Yaw;   // heading only - the car always comes back level
            public float Time;  // Time.time when recorded
        }

        [Header("Sampling")]
        [Tooltip("How often (seconds) to try recording a safe spot while driving.")]
        [SerializeField, Min(0.1f)] private float sampleInterval = 0.5f;

        [Tooltip("Skip a new spot if it's closer than this (metres) to the last one.")]
        [SerializeField, Min(0f)] private float minSpacing = 4f;

        [Tooltip("How many spots to remember. Oldest are dropped first.")]
        [SerializeField, Min(2)] private int maxSamples = 40;

        [Header("What counts as safe")]
        [Tooltip("Layers that count as solid ground. Set to just your Road layer to only respawn on roads.")]
        [SerializeField] private LayerMask groundLayers = ~0;

        [Tooltip("Ground must be within this distance (metres) below the car.")]
        [SerializeField, Min(0.5f)] private float maxGroundDistance = 2.5f;

        [Tooltip("1 = perfectly level. Spots where the car is tipped further than this are ignored.")]
        [SerializeField, Range(0f, 1f)] private float minUpright = 0.85f;

        [Header("Respawn")]
        [Tooltip("Come back to a spot at least this many seconds old (skips the river bank itself).")]
        [SerializeField, Min(0f)] private float secondsBack = 3f;

        [Header("Debug")]
        [SerializeField] private bool showDebugLogs = false;
        [Tooltip("Draws the remembered spots as small spheres in the Scene view.")]
        [SerializeField] private bool drawGizmos = true;

        private readonly List<Sample> samples = new List<Sample>();
        private readonly RaycastHit[] hits = new RaycastHit[8]; // reused every check - no garbage
        private float timer;
        private bool paused;
        private RCC_CarControllerV4 lastCar; // NEW (swap): whose breadcrumbs these are

        /// <summary>How many safe spots are currently remembered.</summary>
        public int Count => samples.Count;

        /// <summary>WaterRespawner pauses recording while the car is in the water / being moved.</summary>
        public void SetPaused(bool value)
        {
            paused = value;
            timer = 0f;
        }

        /// <summary>Forget everything (e.g. after a teleport somewhere unrelated).</summary>
        public void Clear() => samples.Clear();

        private void Update()
        {
            if (paused) return;

            // Time.deltaTime (scaled) so recording stops while the game is paused.
            timer += Time.deltaTime;
            if (timer < sampleInterval) return;
            timer = 0f;

            TrySample();
        }

        private void TrySample()
        {
            // Only while driving - on foot the car is parked and frozen anyway.
            PlayerStateManager psm = PlayerStateManager.Instance;
            if (psm == null || !psm.IsDriving) return;

            RCC_CarControllerV4 car = GetCar();
            if (car == null) return;

            // NEW (swap): a different car - its trail starts fresh.
            if (car != lastCar)
            {
                if (lastCar != null && showDebugLogs)
                    Debug.Log($"[SafeSpotTracker] Car changed ({lastCar.name} → {car.name}) - forgetting {samples.Count} spots");
                samples.Clear();
                lastCar = car;
            }

            Transform carTransform = car.transform;

            // Tipped over / mid-roll? Not a spot we'd want to come back to.
            if (Vector3.Dot(carTransform.up, Vector3.up) < minUpright) return;

            if (!HasGroundBelow(carTransform.position, car.Rigid)) return;

            // Too close to the last spot - nothing new to remember.
            if (samples.Count > 0)
            {
                Vector3 last = samples[samples.Count - 1].Position;
                if ((last - carTransform.position).sqrMagnitude < minSpacing * minSpacing) return;
            }

            samples.Add(new Sample
            {
                Position = carTransform.position,
                Yaw = carTransform.eulerAngles.y,
                Time = Time.time
            });

            if (samples.Count > maxSamples) samples.RemoveAt(0);

            if (showDebugLogs) Debug.Log($"[SafeSpotTracker] Recorded spot #{samples.Count} at {carTransform.position}");
        }

        /// <summary>
        /// Ray straight down from just above the car. The car's own colliders are
        /// ignored (they'd always be "ground"), and so are triggers - which means
        /// water trigger volumes never count as ground.
        /// </summary>
        private bool HasGroundBelow(Vector3 carPosition, Rigidbody carBody)
        {
            Vector3 origin = carPosition + Vector3.up; // start 1 m up so we never begin inside the ground
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, hits, maxGroundDistance + 1f,
                                                groundLayers, QueryTriggerInteraction.Ignore);

            for (int i = 0; i < count; i++)
            {
                if (carBody != null && hits[i].collider.attachedRigidbody == carBody) continue;
                return true;
            }
            return false;
        }

        /// <summary>
        /// Gives the best place to put the car back. Returns false if nothing has
        /// been recorded yet (WaterRespawner then uses its fallback point).
        /// Spots NEWER than the one returned are forgotten - they lie between the
        /// chosen spot and the water.
        /// </summary>
        public bool TryTakeSafeSpot(out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;
            if (samples.Count == 0) return false;

            // Newest sample that is old enough. If ALL are too recent (you went in
            // the water seconds after loading), use the oldest one we have.
            float cutoff = Time.time - secondsBack;
            int index = 0;
            for (int i = samples.Count - 1; i >= 0; i--)
            {
                if (samples[i].Time <= cutoff)
                {
                    index = i;
                    break;
                }
            }

            Sample chosen = samples[index];
            samples.RemoveRange(index + 1, samples.Count - index - 1);

            position = chosen.Position;
            rotation = Quaternion.Euler(0f, chosen.Yaw, 0f);

            if (showDebugLogs) Debug.Log($"[SafeSpotTracker] Handing back spot at {position} ({samples.Count} kept)");
            return true;
        }

        private static RCC_CarControllerV4 GetCar()
        {
            // RCC spawns the car at runtime, so ask for it each time instead of caching.
            return RCC_SceneManager.Instance != null ? RCC_SceneManager.Instance.activePlayerVehicle : null;
        }

        private void OnDrawGizmos()
        {
            if (!drawGizmos) return;
            Gizmos.color = new Color(0.4f, 0.9f, 0.5f, 0.8f);
            foreach (Sample s in samples) Gizmos.DrawWireSphere(s.Position, 0.6f);
        }
    }
}