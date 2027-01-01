// FastTravelPoint.cs
// Location: Assets/Scripts/World/FastTravelPoint.cs
//
// Walk up, press E / A, the screen fades, and the player is somewhere else.
// Works like SkiLaunchPoint and ChairliftBoardingPoint: it doesn't read input or
// show prompts. OnFootState owns the Interact button and asks "is there a fast
// travel point in reach?".
//
// WORKS IN STEAM BUILDS. The chairlift's test fast travel only runs in the Editor
// and Development Builds, so playtesters never get it. This one they do get.
// Untick 'Available In Steam Builds' to keep a point for your own testing.
//
// SETUP:
//   FastTravel_Lodge    <- empty in front of the lodge door + this component
//   Arrive_Snow         <- empty where the player lands, blue arrow = way to face
//                          -> drag into 'Destination'
//   One point goes ONE way. Make a second pair for the trip back, or the player
//   is a long way from their car.

using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using RelaxingDrive.Player;
using RelaxingDrive.UI;

namespace RelaxingDrive.World
{
    public class FastTravelPoint : MonoBehaviour
    {
        [Header("Prompt")]
        [Tooltip("Words shown on the prompt. InteractionPromptUI adds the E / A keycap itself.")]
        [SerializeField] private string promptText = "Travel to the snow";
        [Tooltip("How close (metres) the player must stand.")]
        [SerializeField, Min(0.5f)] private float range = 3f;

        [Header("Where to")]
        [Tooltip("Empty where the player lands. Blue arrow = the way they face.")]
        [SerializeField] private Transform destination;

        [Header("Fade")]
        [Tooltip("Leave empty to find it automatically.")]
        [SerializeField] private ScreenFadeUI screenFade;
        [Tooltip("Shown on the black screen. Leave empty for no message.")]
        [SerializeField] private string message = "Heading to the snow...";
        [SerializeField, Min(0f)] private float fadeOutSeconds = 0.6f;
        [Tooltip("How long the screen stays black. Gives the camera time to settle, so keep it at 0.5 or more.")]
        [SerializeField, Min(0f)] private float holdSeconds = 1.2f;
        [SerializeField, Min(0f)] private float fadeInSeconds = 0.8f;

        [Header("Testing")]
        [Tooltip("Ticked = playtesters can use it. Unticked = only the Editor and Development Builds.")]
        [SerializeField] private bool availableInSteamBuilds = true;

        private static readonly List<FastTravelPoint> registered = new List<FastTravelPoint>();

        // The point running a trip right now. Only one player, so only one trip.
        private static FastTravelPoint active;

        /// <summary>True from the button press until the picture starts to come back.</summary>
        public static bool IsTravelling => active != null;

        public string PromptText => promptText;

        // isDebugBuild is always true in the Editor, and false in a normal Steam build.
        public bool CanTravel => destination != null && (availableInSteamBuilds || Debug.isDebugBuild);

        private void Awake()
        {
            // No automatic search here: guessing a destination could drop the player anywhere.
            if (destination == null)
                Debug.LogWarning($"[FastTravelPoint] 'destination' slot is empty on '{name}' - the prompt won't show.", this);

            if (screenFade == null)
            {
                screenFade = GetComponent<ScreenFadeUI>();
                if (screenFade == null) screenFade = FindFirstObjectByType<ScreenFadeUI>();
                Debug.LogWarning(screenFade != null
                    ? $"[FastTravelPoint] 'screenFade' slot was empty - using '{screenFade.name}'."
                    : "[FastTravelPoint] 'screenFade' slot is empty and no ScreenFadeUI was found - travel will snap with no fade.", this);
            }
        }

        private void OnEnable() => registered.Add(this);

        private void OnDisable()
        {
            registered.Remove(this);

            // Switched off mid-trip: never leave the player frozen behind a black screen.
            if (active != this) return;
            StopAllCoroutines();
            active = null;
            if (screenFade != null) screenFade.HideImmediately();
        }

        /// <summary>The closest usable point within range of 'playerPosition', or null.</summary>
        public static FastTravelPoint FindInRange(Vector3 playerPosition)
        {
            FastTravelPoint best = null;
            float bestSqr = float.MaxValue;

            foreach (FastTravelPoint point in registered)
            {
                if (!point.CanTravel) continue;

                float sqr = (point.transform.position - playerPosition).sqrMagnitude;
                if (sqr <= point.range * point.range && sqr < bestSqr)
                {
                    best = point;
                    bestSqr = sqr;
                }
            }

            return best;
        }

        /// <summary>Start the trip. OnFootState calls this on E / A. False = it couldn't start.</summary>
        public bool Travel()
        {
            if (!CanTravel || IsTravelling) return false;

            active = this;
            StartCoroutine(TravelRoutine());
            return true;
        }

        private IEnumerator TravelRoutine()
        {
            Debug.Log($"[FastTravelPoint] '{name}' -> '{destination.name}'", this);

            // 1. Fade out. OnFootState holds the player still while IsTravelling is true.
            if (screenFade != null)
            {
                screenFade.SetMessage(message);
                yield return screenFade.FadeTo(1f, fadeOutSeconds);
            }

            // 2. Move while nobody can see. Same arrival code as stepping off the SUP,
            //    balloon or chairlift, so the camera ends up behind the player.
            PlayerStateManager psm = PlayerStateManager.Instance;
            if (psm != null && psm.IsOnFoot)
                psm.SwitchToOnFootAt(FindGround(destination.position), LevelFacing(destination));
            else
                Debug.LogWarning("[FastTravelPoint] The player isn't on foot any more - trip cancelled.", this);

            // 3. Stay black while the camera catches up.
            if (holdSeconds > 0f) yield return new WaitForSeconds(holdSeconds);

            // 4. Control back as the picture returns.
            active = null;
            if (screenFade != null)
            {
                yield return screenFade.FadeTo(0f, fadeInSeconds);

                // Another trip could have started during the fade in - leave its message alone.
                if (!IsTravelling) screenFade.SetMessage("");
            }
        }

        /// <summary>Put the player's feet on the ground, so the empty doesn't have to be placed exactly.</summary>
        private Vector3 FindGround(Vector3 point)
        {
            if (Physics.Raycast(point + Vector3.up, Vector3.down, out RaycastHit hit, 10f,
                                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                return hit.point;

            Debug.LogWarning($"[FastTravelPoint] No ground found under '{destination.name}' - the player may fall. " +
                             "Move it just above the ground, and check the ground has a collider.", this);
            return point;
        }

        /// <summary>The way the blue arrow points, kept level so the player never leans.</summary>
        private static Quaternion LevelFacing(Transform t)
        {
            Vector3 facing = t.forward;
            facing.y = 0f;
            return facing.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(facing, Vector3.up) : Quaternion.identity;
        }

        // Scene view: the point, and a line to where it goes.
        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.8f, 0.4f, 1f, 0.9f);
            Gizmos.DrawWireSphere(transform.position, 0.4f);

            if (destination == null) return;
            Gizmos.DrawLine(transform.position, destination.position);
            Gizmos.DrawWireSphere(destination.position, 0.4f);
            Gizmos.DrawLine(destination.position, destination.position + destination.forward * 1.5f);
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.8f, 0.4f, 1f, 0.9f);
            Gizmos.DrawWireSphere(transform.position, range);
        }
    }
}