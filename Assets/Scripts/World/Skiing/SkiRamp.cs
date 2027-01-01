// SkiRamp.cs
// Location: Assets/Scripts/World/Skiing/SkiRamp.cs
//
// A launch line. Crossing it throws the skier higher than a normal jump.
//
// It's a line instead of a trigger collider because the skier has no Rigidbody
// (so triggers wouldn't fire), and because a line can't be missed: we check
// whether the skier was behind it last frame and is past it this frame, which
// works the same at 30 FPS on the Deck and 60+ FPS on PC.
//
// SETUP:
//   1. Your ramp model, with a Mesh Collider so the skier glides up it.
//   2. An empty at the ramp's top edge (the lip), blue arrow pointing DOWNHILL.
//      Add SkiRamp. Set Width to match the ramp.
//   A ramp model is optional - the line launches the skier on plain snow too.

using System.Collections.Generic;
using UnityEngine;

namespace RelaxingDrive.World
{
    public class SkiRamp : MonoBehaviour
    {
        [Tooltip("How high the skier is thrown above the slope, in metres. A normal jump is 1.")]
        [SerializeField, Min(0f)] private float launchHeight = 2.5f;

        [Tooltip("Width of the launch line, in metres.")]
        [SerializeField, Min(0.5f)] private float width = 3f;

        // Skier must be within this height of the line, so one jumping far overhead isn't caught.
        private const float HeightTolerance = 2f;

        private static readonly List<SkiRamp> registered = new List<SkiRamp>();

        public float LaunchHeight => launchHeight;

        private void OnEnable() => registered.Add(this);
        private void OnDisable() => registered.Remove(this);

        /// <summary>The ramp whose line was crossed moving from 'from' to 'to', or null.</summary>
        public static SkiRamp FindCrossed(Vector3 from, Vector3 to)
        {
            foreach (SkiRamp ramp in registered)
                if (ramp.WasCrossed(from, to)) return ramp;
            return null;
        }

        private bool WasCrossed(Vector3 from, Vector3 to)
        {
            Vector3 lip = transform.position;
            if (Mathf.Abs(from.y - lip.y) > HeightTolerance) return false;

            Vector3 forward = transform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f) return false;
            forward.Normalize();

            // Dot product with 'forward' = how far past the line we are (negative = before it).
            if (Vector3.Dot(from - lip, forward) >= 0f) return false;
            if (Vector3.Dot(to - lip, forward) < 0f) return false;

            Vector3 right = Vector3.Cross(Vector3.up, forward);
            return Mathf.Abs(Vector3.Dot(to - lip, right)) <= width * 0.5f;
        }

        private void OnDrawGizmos()
        {
            Vector3 forward = transform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f) return;
            forward.Normalize();

            Vector3 half = Vector3.Cross(Vector3.up, forward) * (width * 0.5f);
            Vector3 lip = transform.position;

            Gizmos.color = new Color(1f, 0.6f, 0.1f);
            Gizmos.DrawLine(lip - half, lip + half);
            Gizmos.DrawLine(lip, lip + forward * 2f);
            Gizmos.DrawLine(lip, lip + Vector3.up * launchHeight);
        }
    }
}
