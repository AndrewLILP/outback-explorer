// SkiObstacle.cs
// Location: Assets/Scripts/World/Skiing/SkiObstacle.cs
//
// A log or rock on the run. Jump over it, steer round it, or clip it:
// clipping only slows the skier for a moment and hops them over. No crashes.
//
// This class only answers "is the skier touching me?". SkiRunMover decides
// what happens next.
//
// SETUP: add to the log / rock object, then set Size so the red box in the
// Scene view covers the model. The box sits on TOP of this object's pivot, so
// put the pivot at snow level. Size is in metres and ignores the object's scale.
// The model can keep its collider; the skier never treats it as snow.

using System.Collections.Generic;
using UnityEngine;

namespace RelaxingDrive.World
{
    public class SkiObstacle : MonoBehaviour
    {
        [Tooltip("Across (X), height (Y) and along (Z) in metres. A normal 1 m jump clears about 0.6 high.")]
        [SerializeField] private Vector3 size = new Vector3(2f, 0.6f, 0.6f);

        private static readonly List<SkiObstacle> registered = new List<SkiObstacle>();

        private void OnEnable() => registered.Add(this);
        private void OnDisable() => registered.Remove(this);

        /// <summary>The obstacle touching a skier at 'position', or null.</summary>
        public static SkiObstacle FindHit(Vector3 position, float skierRadius)
        {
            foreach (SkiObstacle obstacle in registered)
                if (obstacle.Touches(position, skierRadius)) return obstacle;
            return null;
        }

        private bool Touches(Vector3 position, float skierRadius)
        {
            Vector3 offset = position - transform.position;

            // Cheapest test first. 1 m below the pivot allows for the slope's drop.
            if (offset.y > size.y || offset.y < -1f) return false;

            // Turn the offset into "how far across / along", using only this object's heading.
            Quaternion heading = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
            Vector3 local = Quaternion.Inverse(heading) * offset;

            return Mathf.Abs(local.x) <= size.x * 0.5f + skierRadius &&
                   Mathf.Abs(local.z) <= size.z * 0.5f + skierRadius;
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.35f, 0.3f);
            Gizmos.matrix = Matrix4x4.TRS(transform.position, Quaternion.Euler(0f, transform.eulerAngles.y, 0f), Vector3.one);
            Gizmos.DrawWireCube(new Vector3(0f, size.y * 0.5f, 0f), size);
            Gizmos.matrix = Matrix4x4.identity;
        }
    }
}
