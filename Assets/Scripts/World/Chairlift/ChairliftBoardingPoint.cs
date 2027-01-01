// ChairliftBoardingPoint.cs
// Location: Assets/Scripts/World/Chairlift/ChairliftBoardingPoint.cs
//
// Where the player walks up, presses E / A, and waits for a chair.
// Works like SkiLaunchPoint: it doesn't read input or show prompts. OnFootState
// owns the Interact button and asks "is there a lift in reach?".
//
// SETUP: empty at the bottom of the lift, directly under the UP cable, blue
// arrow pointing uphill. Drag the Chairlift into 'Lift'.
// To change the words on screen, edit 'Prompt Text' here in the Inspector.

using System.Collections.Generic;
using UnityEngine;

namespace RelaxingDrive.World
{
    public class ChairliftBoardingPoint : MonoBehaviour
    {
        [Tooltip("Words shown on the prompt. InteractionPromptUI adds the E / A keycap itself.")]
        [SerializeField] private string promptText = "Ride chairlift";

        [Tooltip("How close (metres) the player must stand.")]
        [SerializeField, Min(0.5f)] private float range = 3f;

        [Tooltip("Leave empty to find it automatically.")]
        [SerializeField] private Chairlift lift;

        private static readonly List<ChairliftBoardingPoint> registered = new List<ChairliftBoardingPoint>();

        public Chairlift Lift => lift;
        public string PromptText => promptText;
        public bool CanBoard => lift != null && lift.IsReady;

        /// <summary>Which way the player faces while waiting (level, even if this object is tilted).</summary>
        public Quaternion WaitRotation
        {
            get
            {
                Vector3 facing = transform.forward;
                facing.y = 0f;
                return facing.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(facing, Vector3.up) : Quaternion.identity;
            }
        }

        private void Awake()
        {
            if (lift != null) return;

            lift = GetComponent<Chairlift>();
            if (lift == null) lift = FindFirstObjectByType<Chairlift>();
            Debug.LogWarning(lift != null
                ? $"[ChairliftBoardingPoint] 'lift' slot was empty - using '{lift.name}'."
                : "[ChairliftBoardingPoint] 'lift' slot is empty and no Chairlift was found - the prompt won't show.", this);
        }

        private void OnEnable() => registered.Add(this);
        private void OnDisable() => registered.Remove(this);

        /// <summary>The closest usable boarding point within range of 'playerPosition', or null.</summary>
        public static ChairliftBoardingPoint FindInRange(Vector3 playerPosition)
        {
            ChairliftBoardingPoint best = null;
            float bestSqr = float.MaxValue;

            foreach (ChairliftBoardingPoint point in registered)
            {
                if (!point.CanBoard) continue;

                float sqr = (point.transform.position - playerPosition).sqrMagnitude;
                if (sqr <= point.range * point.range && sqr < bestSqr)
                {
                    best = point;
                    bestSqr = sqr;
                }
            }

            return best;
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.2f, 1f, 0.4f, 0.8f);
            Gizmos.DrawWireSphere(transform.position, 0.4f);
            Gizmos.DrawLine(transform.position, transform.position + transform.forward * 1.5f);
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.2f, 1f, 0.4f, 0.8f);
            Gizmos.DrawWireSphere(transform.position, range);
        }
    }
}
