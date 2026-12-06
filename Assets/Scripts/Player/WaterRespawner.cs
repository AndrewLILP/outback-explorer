// WaterRespawner.cs
// Location: Assets/Scripts/Player/WaterRespawner.cs
//
// The graceful "back on the road" sequence, run when a WaterRespawnZone
// reports the player's car in the water:
//
//   1. Driving input off (engine keeps idling - no restart noise).
//   2. Optional splash sound.
//   3. Fade to black with a short, cosy message.
//   4. While the screen is black: move the car to the last safe road spot
//      (SafeSpotTracker), stopped dead, facing the way it was driving.
//   5. Hold the message a moment, give control back, fade in.
//
// The MESSAGES live here in the Inspector - edit, add or remove lines freely.
// One is picked at random each time, never the same one twice in a row.
// A WaterRespawnZone can override them for its own spot.
//
// RCC-specific on purpose (like SpeedLimitRespawner): moving a car isn't part
// of IVehicleController. We also call RCC's SetCanControl directly instead of
// the adapter's, because the adapter's version kills/starts the engine - which
// would play the engine start sound every time you fell in a river.
//
// Setup: one empty GameObject "WaterRespawn" with
//   WaterRespawner + SafeSpotTracker, and a ScreenFadeUI (+ UIDocument)
//   on the same object or anywhere in the scene.
//   Drag the scene-start spawn point into Fallback Point.

using System.Collections;
using UnityEngine;
using RelaxingDrive.UI;

namespace RelaxingDrive.Player
{
    public class WaterRespawner : MonoBehaviour
    {
        [Header("References (auto-found if left empty)")]
        [SerializeField] private SafeSpotTracker tracker;
        [SerializeField] private ScreenFadeUI screenFade;

        [Tooltip("Used only if no safe spot is remembered yet (e.g. straight after loading). " +
                 "Drag in the scene-start spawn point the old RCC_Teleporter used.")]
        [SerializeField] private Transform fallbackPoint;

        [Header("Messages - edit freely")]
        [Tooltip("One is picked at random each time. Leave the list empty for no message.")]
        [SerializeField, TextArea(1, 3)] private string[] messages =
        {
            "Bit too wet for the car. Back on the road.",
            "The fish say hello. Let's try the road instead.",
            "No harm done - the car's had a wash."
        };

        [Header("Timing (seconds)")]
        [SerializeField, Min(0f)] private float fadeOutSeconds = 0.6f;
        [Tooltip("How long the black screen + message stays up.")]
        [SerializeField, Min(0f)] private float holdSeconds = 1.6f;
        [SerializeField, Min(0f)] private float fadeInSeconds = 0.8f;

        [Header("Sound (optional)")]
        [Tooltip("Leave empty for no sound.")]
        [SerializeField] private AudioClip splashClip;
        [SerializeField, Range(0f, 1f)] private float splashVolume = 0.8f;

        [Header("Placement")]
        [Tooltip("Lift (metres) so the wheels drop gently onto the road instead of starting inside it.")]
        [SerializeField, Min(0f)] private float liftOnRespawn = 0.4f;

        [Header("Debug")]
        [SerializeField] private bool showDebugLogs = true;

        /// <summary>True while the sequence is running (fade, move, fade back).</summary>
        public bool IsRespawning { get; private set; }

        private int lastMessageIndex = -1;

        private void Awake()
        {
            if (tracker == null)
            {
                tracker = GetComponent<SafeSpotTracker>();
                if (tracker == null) tracker = FindFirstObjectByType<SafeSpotTracker>();
                Debug.LogWarning(tracker != null
                    ? $"[WaterRespawner] 'tracker' slot was empty - using '{tracker.name}'."
                    : "[WaterRespawner] 'tracker' slot is empty and no SafeSpotTracker found - the car will always go to the Fallback Point.", this);
            }

            if (screenFade == null)
            {
                screenFade = GetComponent<ScreenFadeUI>();
                if (screenFade == null) screenFade = FindFirstObjectByType<ScreenFadeUI>();
                Debug.LogWarning(screenFade != null
                    ? $"[WaterRespawner] 'screenFade' slot was empty - using '{screenFade.name}'."
                    : "[WaterRespawner] 'screenFade' slot is empty and no ScreenFadeUI found - respawns will snap with no fade or message.", this);
            }

            if (fallbackPoint == null)
                Debug.LogWarning("[WaterRespawner] 'fallbackPoint' slot is empty - if no safe spot is remembered yet, the car can't be moved.", this);
        }

        /// <summary>
        /// Start the sequence. Ignored if one is already running - the car has
        /// several colliders, so the water zone usually reports it more than once.
        /// </summary>
        public void Respawn(RCC_CarControllerV4 car, string messageOverride = null)
        {
            if (IsRespawning || car == null) return;

            string message = string.IsNullOrWhiteSpace(messageOverride) ? PickMessage() : messageOverride;
            StartCoroutine(RespawnRoutine(car, message));
        }

        private IEnumerator RespawnRoutine(RCC_CarControllerV4 car, string message)
        {
            IsRespawning = true;
            Log($"Car in the water - respawning (\"{message}\")");

            // Stop recording: spots taken while sinking are not safe.
            if (tracker != null) tracker.SetPaused(true);

            // 1. Steering/throttle off, engine keeps running.
            car.SetCanControl(false);

            // 2. Splash.
            if (splashClip != null)
                AudioSource.PlayClipAtPoint(splashClip, car.transform.position, splashVolume);

            // 3. Fade out with the message.
            if (screenFade != null)
            {
                screenFade.SetMessage(message);
                yield return screenFade.FadeTo(1f, fadeOutSeconds);
            }

            // 4. Screen is black - move the car where nobody can see it happen.
            if (car != null && TryGetDestination(out Vector3 position, out Quaternion rotation))
            {
                RCC.Transport(car, position + Vector3.up * liftOnRespawn, rotation);

                // Stopped dead, so it doesn't roll off the road it just landed on.
                Rigidbody body = car.Rigid;
                if (body != null && !body.isKinematic)
                {
                    body.linearVelocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                }
                Log($"Car moved to {position}");
            }
            else
            {
                Debug.LogWarning("[WaterRespawner] Nowhere to put the car - no safe spot remembered and no Fallback Point.", this);
            }

            // 5. Let the message be read (scaled time - pausing freezes the sequence).
            if (holdSeconds > 0f) yield return new WaitForSeconds(holdSeconds);

            // Control back as the picture returns - but only if still driving
            // (the player can't get out mid-fade, but never assume).
            PlayerStateManager psm = PlayerStateManager.Instance;
            if (car != null && psm != null && psm.IsDriving) car.SetCanControl(true);

            if (screenFade != null)
            {
                yield return screenFade.FadeTo(0f, fadeInSeconds);
                screenFade.SetMessage("");
            }

            if (tracker != null) tracker.SetPaused(false);
            IsRespawning = false;
        }

        private bool TryGetDestination(out Vector3 position, out Quaternion rotation)
        {
            if (tracker != null && tracker.TryTakeSafeSpot(out position, out rotation)) return true;

            if (fallbackPoint != null)
            {
                Log("No safe spot remembered - using the Fallback Point");
                position = fallbackPoint.position;
                rotation = fallbackPoint.rotation;
                return true;
            }

            position = Vector3.zero;
            rotation = Quaternion.identity;
            return false;
        }

        /// <summary>Random message, never the same one twice in a row. Empty list = no message.</summary>
        private string PickMessage()
        {
            if (messages == null || messages.Length == 0) return "";
            if (messages.Length == 1) return messages[0];

            int index;
            do { index = Random.Range(0, messages.Length); } while (index == lastMessageIndex);
            lastMessageIndex = index;
            return messages[index];
        }

        private void OnDisable()
        {
            // If this object is turned off mid-sequence, don't leave the player stuck.
            if (!IsRespawning) return;
            IsRespawning = false;
            if (tracker != null) tracker.SetPaused(false);
            if (screenFade != null) screenFade.HideImmediately();

            RCC_CarControllerV4 car = RCC_SceneManager.Instance != null ? RCC_SceneManager.Instance.activePlayerVehicle : null;
            PlayerStateManager psm = PlayerStateManager.Instance;
            if (car != null && psm != null && psm.IsDriving) car.SetCanControl(true);
        }

        private void Log(string message)
        {
            if (showDebugLogs) Debug.Log($"[WaterRespawner] {message}", this);
        }
    }
}