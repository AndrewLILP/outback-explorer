// SkiLaunchPoint.cs
// Location: Assets/Scripts/World/Skiing/SkiLaunchPoint.cs
//
// Marks a pair of skis as something the player can walk up to and use.
// Put it on the same GameObject as SkiRunMover.
//
// Works exactly like RiverLaunchPoint: it doesn't read input or show prompts.
// OnFootState owns the Interact button and asks "are any skis in reach?".

using System.Collections.Generic;
using UnityEngine;

namespace RelaxingDrive.World
{
    [RequireComponent(typeof(SkiRunMover))]
    public class SkiLaunchPoint : MonoBehaviour
    {
        [Tooltip("How close (metres, from the skis) the player must stand.")]
        [SerializeField, Min(0.5f)] private float range = 3f;

        [Tooltip("Action text for the prompt. InteractionPromptUI adds the E / A keycap itself.")]
        [SerializeField] private string promptText = "Put on skis";

        private static readonly List<SkiLaunchPoint> registered = new List<SkiLaunchPoint>();

        private SkiRunMover skis;

        public SkiRunMover Skis => skis;
        public string PromptText => promptText;

        /// <summary>Only offered while the skis are waiting at the top.</summary>
        public bool CanLaunch => skis != null && skis.IsReady;

        private void Awake() => skis = GetComponent<SkiRunMover>();
        private void OnEnable() => registered.Add(this);
        private void OnDisable() => registered.Remove(this);

        /// <summary>The closest available skis within range of 'playerPosition', or null.</summary>
        public static SkiLaunchPoint FindInRange(Vector3 playerPosition)
        {
            SkiLaunchPoint best = null;
            float bestSqr = float.MaxValue;

            foreach (SkiLaunchPoint point in registered)
            {
                if (!point.CanLaunch) continue;

                float sqr = (point.transform.position - playerPosition).sqrMagnitude;
                if (sqr <= point.range * point.range && sqr < bestSqr)
                {
                    best = point;
                    bestSqr = sqr;
                }
            }

            return best;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.2f, 1f, 0.4f, 0.8f);
            Gizmos.DrawWireSphere(transform.position, range);
        }
    }
}
