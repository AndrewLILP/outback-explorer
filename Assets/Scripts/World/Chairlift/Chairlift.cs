// Chairlift.cs
// Location: Assets/Scripts/World/Chairlift/Chairlift.cs
//
// A chairlift that never stops turning. Chairs go up one side, round the top,
// down the other side and round the bottom. A player who boards waits for the
// next chair, sits, rides up and steps off. No Rigidbody, no way to fall.
//
// YOU ONLY PLACE ONE CHAIR. It's copied along the whole loop when Play starts,
// keeping the height and direction you gave it in the Scene view.
//
// What a rider goes through:
//   Waiting   - standing at the boarding point until a chair comes round
//   SittingOn - sliding back onto the seat as the chair arrives
//   Riding    - carried up
//   SteppingOff - from the seat to the step-off spot
//
// This class does NOT read input or move the camera. ChairliftState does that.
//
// UPDATED (1 Jan 2027, chair count and wait): changes marked "NEW (count)".
//   - Number Of Chairs replaces Chair Spacing: choose how many chairs you want and
//     the gap between them is worked out (loop length / number of chairs).
//   - Wait Seconds: the longest the player ever waits, however few chairs there are.
//     If the next chair is too far away, the whole cable is moved on when the
//     player boards, so a chair is that many seconds away.
//
// UPDATED (1 Jan 2027, fast travel): changes marked "NEW (test)".
//   - Fast Travel For Testing: tick it, and E / A on the lift jumps to the second
//     last route point. Never works in a release build (Development Build off),
//     the same rule as DayCycleDebugKeys.
//
// SETUP:
//   Chairlift             <- empty, scale (1,1,1) + Chairlift + PathRoute (UNTICK Loop)
//     Lift_00, _01 ...    <- empties along the UP cable, bottom to top. Dip the first
//                            one or two, so the seat is about 0.5 m above the snow.
//   One chair from the lift model -> 'Chair'. Leave it hanging on the UP cable.
//   Switch off the model's other chairs. Nothing that moves may be ticked Static.
//   Lift_SeatPoint        <- empty, child of that chair, on the seat -> 'Seat Point'
//   Lift_StepOff          <- empty at the top, blue arrow = way to walk -> 'Step Off Spot'
//   Lift_Boarding         <- empty at the bottom + ChairliftBoardingPoint

using System.Collections.Generic;
using UnityEngine;

namespace RelaxingDrive.World
{
    public class Chairlift : MonoBehaviour
    {
        private enum RidePhase { None, Waiting, SittingOn, Riding, SteppingOff }

        [Header("References (auto-found if left empty)")]
        [Tooltip("The UP cable. A PathRoute with Loop UNTICKED, points from bottom to top.")]
        [SerializeField] private PathRoute route;
        [Tooltip("One chair, hanging on the UP cable. Copies of it fill the lift.")]
        [SerializeField] private Transform chair;
        [Tooltip("Empty on the seat of that chair, where the player's hips go.")]
        [SerializeField] private Transform seatPoint;
        [Tooltip("Where the player gets off, blue arrow = way to walk. Empty = just past the top of the route.")]
        [SerializeField] private Transform stepOffSpot;

        [Header("Lift")]
        [Tooltip("Metres per second. 2.5 is a gentle, old-fashioned lift.")]
        [SerializeField, Min(0.3f)] private float speed = 2.5f;
        [Tooltip("NEW (count): how many chairs are on the whole lift, spread out evenly. 1 = just the player's. Takes effect when Play starts.")]
        [SerializeField, Range(1, 40)] private int numberOfChairs = 1;
        [Tooltip("NEW (count): the longest the player waits for a chair, in seconds. Can be changed during Play.")]
        [SerializeField, Min(0f)] private float waitSeconds = 2f;
        [Tooltip("Metres from the UP cable to the DOWN cable. + = to the right when looking uphill, - = left.")]
        [SerializeField] private float downCableOffset = 3f;

        [Header("Getting on and off (seconds)")]
        [SerializeField, Min(0.1f)] private float sitSeconds = 0.8f;
        [SerializeField, Min(0.1f)] private float stepOffSeconds = 0.9f;

        [Header("Testing (NEW)")]
        [Tooltip("Press E / A on the lift to jump to the second last route point. Can be ticked during Play. Ignored in release builds.")]
        [SerializeField] private bool fastTravelForTesting = false;

        private const float HipsAboveSeat = 0.1f;  // hip joints sit a little above the seat surface

        /// <summary>Raised when the player is standing at the top. ChairliftState hands back to walking.</summary>
        public event System.Action OnRideFinished;

        private readonly List<Transform> chairs = new List<Transform>();
        private int chairCount;
        private float gap;         // metres between chairs, worked out from the number of chairs
        private float turnRadius;
        private float turnLength;
        private float loopLength;
        private float travelled;   // how far the whole cable has moved

        // Where things sit compared with the cable directly above them.
        private Vector3 chairOffset;
        private Quaternion chairRotation = Quaternion.identity;
        private Vector3 seatOffset = new Vector3(0f, -1.5f, 0f);

        private RidePhase phase = RidePhase.None;
        private Transform rider;
        private float hipHeight;
        private int riderChair;
        private float boardAt;     // metres along the route
        private float leaveAt;
        private float phaseTime;
        private Vector3 fromPosition, leavePosition;
        private Quaternion fromRotation, leaveRotation;

        public PathRoute Route => route;
        public bool IsReady => enabled && phase == RidePhase.None;

        /// <summary>0 = standing, 1 = sitting. SittingPose follows this.</summary>
        public float SitAmount { get; private set; }

        /// <summary>The longest the player can wait for a chair, in seconds.</summary>
        public float LongestWait => Mathf.Min(gap / speed, waitSeconds); // NEW (count)

        #region Setup

        private void Awake()
        {
            if (route == null)
            {
                route = GetComponent<PathRoute>();
                if (route == null) route = FindLiftRouteInScene();
                Debug.LogWarning(route != null
                    ? $"[Chairlift] 'route' slot was empty - using '{route.name}'."
                    : "[Chairlift] 'route' slot is empty and no PathRoute with 'lift' in its name was found.", this);
            }

            if (chair == null)
                Debug.LogWarning("[Chairlift] 'chair' slot is empty - the lift works, but no chairs will be seen.", this);

            if (stepOffSpot == null)
                Debug.LogWarning("[Chairlift] 'stepOffSpot' slot is empty - the player will get off just past the top of the route.", this);
        }

        // Start, not Awake: PathRoute builds its curve in its own Awake.
        private void Start()
        {
            if (route == null || !route.IsValid)
            {
                Debug.LogWarning($"[Chairlift] '{name}' has no valid route (needs at least 2 child points) - the lift is off.", this);
                enabled = false;
                return;
            }

            if (route.Loop)
                Debug.LogWarning($"[Chairlift] '{route.name}' has Loop ticked - untick it. The way down is made automatically.", this);

            turnRadius = Mathf.Max(0.25f, Mathf.Abs(downCableOffset) * 0.5f);
            turnLength = Mathf.PI * turnRadius;
            loopLength = 2f * (route.TotalLength + turnLength);

            // NEW (count): you choose the chairs, the gap follows.
            chairCount = Mathf.Max(1, numberOfChairs);
            gap = loopLength / chairCount;

            if (chair != null)
            {
                MeasureChair();
                CreateChairs();
            }
            PlaceChairs();

            Debug.Log($"[Chairlift] '{name}' running: {route.TotalLength:0} m, {chairCount} chair(s) {gap:0} m apart, " +
                      $"ride ~{route.TotalLength / speed:0} s, longest wait {LongestWait:0} s", this);
        }

        /// <summary>By name on purpose: the ski run is a PathRoute too, and the lift must never follow that.</summary>
        private static PathRoute FindLiftRouteInScene()
        {
            foreach (PathRoute candidate in FindObjectsByType<PathRoute>(FindObjectsSortMode.None))
                if (!candidate.Loop && candidate.name.ToLowerInvariant().Contains("lift")) return candidate;
            return null;
        }

        /// <summary>
        /// Remember how the chair hangs compared with the cable above it. Every copy
        /// gets the same offset, so the model's own pivot and scale don't matter.
        /// </summary>
        private void MeasureChair()
        {
            GetCablePose(NearestDistance(chair.position), out Vector3 cable, out Quaternion heading);
            Quaternion toLocal = Quaternion.Inverse(heading);

            chairOffset = toLocal * (chair.position - cable);
            chairRotation = toLocal * chair.rotation;

            Renderer[] renderers = chair.GetComponentsInChildren<Renderer>();
            if (renderers.Length > 0)
            {
                Bounds bounds = renderers[0].bounds;
                foreach (Renderer r in renderers) bounds.Encapsulate(r.bounds);

                if (bounds.size.y > 5f)
                    Debug.LogWarning($"[Chairlift] 'chair' ({chair.name}) is {bounds.size.y:0.0} m tall - that looks like a tower " +
                                     "or the whole lift. Drag in a single chair.", this);

                if (seatPoint == null)
                    seatOffset = toLocal * (new Vector3(bounds.center.x, bounds.min.y + 0.5f, bounds.center.z) - cable);
            }

            if (seatPoint != null)
                seatOffset = toLocal * (seatPoint.position - cable);
            else
                Debug.LogWarning("[Chairlift] 'seatPoint' slot is empty - guessing where the seat is from the chair's size.", this);

            float sideways = Mathf.Abs(chairOffset.x);
            if (sideways > 1f)
                Debug.LogWarning($"[Chairlift] The chair hangs {sideways:0.0} m to the side of the route - " +
                                 "the route should follow the cable that chair is on.", this);
        }

        private void CreateChairs()
        {
#if UNITY_EDITOR
            foreach (Transform part in chair.GetComponentsInChildren<Transform>())
            {
                if (!part.gameObject.isStatic) continue;
                Debug.LogWarning($"[Chairlift] '{part.name}' is ticked Static, so it can't move. Untick Static on the chair " +
                                 "and its children.", part);
                break;
            }
#endif
            // Moving colliders would shove the player about.
            foreach (Collider c in chair.GetComponentsInChildren<Collider>()) c.enabled = false;

            chairs.Add(chair);
            for (int i = 1; i < chairCount; i++)
            {
                // Same parent = same scale (this model is scaled by 100).
                Transform copy = Instantiate(chair, chair.parent);
                copy.name = $"{chair.name} (copy {i})";
                chairs.Add(copy);
            }
        }

        #endregion

        #region Called by ChairliftState

        /// <summary>Start waiting for a chair. 'riderHipHeight' = hips above the feet when standing.</summary>
        public void Board(Transform newRider, float riderHipHeight, Vector3 waitPosition, Quaternion waitRotation)
        {
            if (!IsReady) return;

            rider = newRider;
            hipHeight = riderHipHeight;
            SitAmount = 0f;

            fromPosition = SnapToGround(waitPosition);
            fromRotation = waitRotation;
            boardAt = NearestDistance(waitPosition);
            FindLeavePose();

            if (leaveAt <= boardAt + 1f)
                Debug.LogWarning("[Chairlift] The step-off spot isn't further up than the boarding point. " +
                                 "Check the route runs from bottom to top.", this);

            BringChairCloser();
            phase = RidePhase.Waiting;
            rider.SetPositionAndRotation(fromPosition, fromRotation);
        }

        /// <summary>
        /// NEW (count): with one chair on a long lift, the natural wait could be minutes.
        /// If the next chair would take longer than Wait Seconds, move the cable on so it
        /// is exactly that far away. If one is already closer, nothing jumps.
        /// </summary>
        private void BringChairCloser()
        {
            float nearest = loopLength;
            for (int i = 0; i < chairCount; i++)
                nearest = Mathf.Min(nearest, DistanceToGo(i));

            // distance = speed x time. Never quite 0: a rounding error could put the chair
            // just PAST the player, and it would have to go all the way round again.
            float allowed = Mathf.Max(0.05f, speed * waitSeconds);
            if (nearest <= allowed) return;

            travelled = Mathf.Repeat(travelled + nearest - allowed, loopLength);
            PlaceChairs();
        }

        /// <summary>
        /// NEW (test): jump to the second last route point. ChairliftState calls this on
        /// E / A. Works while waiting too, so one extra press skips the whole trip.
        /// </summary>
        public void TryFastTravel()
        {
            // isDebugBuild is always true in the Editor, and false in a release build.
            if (!fastTravelForTesting || !Debug.isDebugBuild) return;
            if (rider == null || phase == RidePhase.None || phase == RidePhase.SteppingOff) return;

            if (route.PointCount < 3)
            {
                Debug.LogWarning("[Chairlift] Fast travel needs at least 3 route points - the second last of 2 is the bottom.", this);
                return;
            }

            // Stop just short of the step-off, so the normal ending still plays.
            float target = NearestDistance(route.Points[route.PointCount - 2].position);
            target = Mathf.Min(target, leaveAt - 0.5f);

            if (phase == RidePhase.Waiting)
            {
                riderChair = 0; // any chair will do, they all move together
            }
            else
            {
                // Compared with the boarding point, not the bottom wheel, so a chair still
                // coming round the wheel counts as "behind". Already past it = nothing to skip.
                float soFar = Mathf.Repeat(LoopPosition(riderChair) - boardAt + turnLength, loopLength) - turnLength;
                if (soFar >= target - boardAt) return;
            }

            // Move the whole cable, so every chair keeps its place.
            travelled = Mathf.Repeat(travelled + target - LoopPosition(riderChair), loopLength);
            phase = RidePhase.Riding;
            SitAmount = 1f;

            PlaceChairs();
            CarryRider(0f);
            Debug.Log($"[Chairlift] TEST: fast travelled to '{route.Points[route.PointCount - 2].name}'", this);
        }

        public void ReleaseRider()
        {
            rider = null;
            phase = RidePhase.None;
            SitAmount = 0f;
        }

        #endregion

        #region Every frame

        private void Update()
        {
            float step = speed * Time.deltaTime;
            if (step <= 0f) return; // paused

            if (phase == RidePhase.Waiting) LookForChair(step);

            travelled = Mathf.Repeat(travelled + step, loopLength);
            PlaceChairs();
            CarryRider(Time.deltaTime);
        }

        /// <summary>How far round the loop chair 'i' is. 0 = bottom of the up cable.</summary>
        private float LoopPosition(int i) => Mathf.Repeat(travelled + i * gap, loopLength);

        private void PlaceChairs()
        {
            for (int i = 0; i < chairs.Count; i++)
            {
                GetLoopPose(LoopPosition(i), out Vector3 cable, out Quaternion heading);
                chairs[i].SetPositionAndRotation(cable + heading * chairOffset, heading * chairRotation);
            }
        }

        /// <summary>
        /// How far chair 'i' must travel before the player starts to sit. That happens
        /// 'sitSeconds' before the boarding point, so both arrive together.
        /// </summary>
        private float DistanceToGo(int i) =>
            Mathf.Repeat(boardAt - speed * sitSeconds - LoopPosition(i), loopLength);

        /// <summary>Take the first chair that is close enough.</summary>
        private void LookForChair(float step)
        {
            for (int i = 0; i < chairCount; i++)
            {
                if (DistanceToGo(i) >= step) continue;

                riderChair = i;
                phase = RidePhase.SittingOn;
                phaseTime = 0f;
                return;
            }
        }

        private void CarryRider(float dt)
        {
            if (rider == null || phase == RidePhase.None || phase == RidePhase.Waiting) return;

            phaseTime += dt;
            GetLoopPose(LoopPosition(riderChair), out Vector3 cable, out Quaternion heading);

            // The rider's position is their FEET. Sitting puts the hips on the seat,
            // so the feet go one hip-height below it.
            Vector3 seated = cable + heading * seatOffset + Vector3.up * (HipsAboveSeat - hipHeight);

            switch (phase)
            {
                case RidePhase.SittingOn:
                {
                    float t = Mathf.Clamp01(phaseTime / sitSeconds);
                    SitAmount = Mathf.SmoothStep(0f, 1f, t);
                    rider.SetPositionAndRotation(Vector3.Lerp(fromPosition, seated, SitAmount),
                                                 Quaternion.Slerp(fromRotation, heading, SitAmount));
                    if (t >= 1f) phase = RidePhase.Riding;
                    break;
                }

                case RidePhase.Riding:
                {
                    rider.SetPositionAndRotation(seated, heading);
                    if (LoopPosition(riderChair) < leaveAt) break;

                    phase = RidePhase.SteppingOff;
                    phaseTime = 0f;
                    fromPosition = seated;
                    fromRotation = heading;
                    break;
                }

                case RidePhase.SteppingOff:
                {
                    float t = Mathf.Clamp01(phaseTime / stepOffSeconds);
                    float eased = Mathf.SmoothStep(0f, 1f, t);
                    SitAmount = 1f - eased;
                    rider.SetPositionAndRotation(Vector3.Lerp(fromPosition, leavePosition, eased),
                                                 Quaternion.Slerp(fromRotation, leaveRotation, eased));
                    if (t >= 1f) OnRideFinished?.Invoke(); // ChairliftState -> OnFootState
                    break;
                }
            }
        }

        private void FindLeavePose()
        {
            if (stepOffSpot != null)
            {
                leavePosition = SnapToGround(stepOffSpot.position);
                Vector3 facing = stepOffSpot.forward;
                facing.y = 0f;
                leaveRotation = facing.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(facing, Vector3.up) : Quaternion.identity;
                leaveAt = NearestDistance(stepOffSpot.position);
            }
            else
            {
                GetCablePose(route.TotalLength, out Vector3 top, out leaveRotation);
                leavePosition = SnapToGround(top + leaveRotation * Vector3.forward * 2f);
                leaveAt = route.TotalLength;
            }

            // Never ride round the top wheel, and never miss the stop.
            leaveAt = Mathf.Min(leaveAt, route.TotalLength - 0.1f);
        }

        #endregion

        #region Path maths

        /// <summary>
        /// A point on the whole loop. It has four parts, like a running track: straight up,
        /// half circle, straight down, half circle.
        /// </summary>
        private void GetLoopPose(float at, out Vector3 position, out Quaternion heading)
        {
            float length = route.TotalLength;
            float side = downCableOffset >= 0f ? 1f : -1f;
            Vector3 across = new Vector3(side * turnRadius, 0f, 0f); // cable to wheel centre

            if (at < length)
            {
                GetCablePose(at, out position, out heading); // up
                return;
            }
            at -= length;

            if (at < turnLength)
            {
                GetCablePose(length, out Vector3 top, out Quaternion up);
                float angle = at / turnRadius; // radians = arc length / radius
                position = top + up * (across - across * Mathf.Cos(angle) + Vector3.forward * (turnRadius * Mathf.Sin(angle)));
                heading = up * Quaternion.Euler(0f, side * angle * Mathf.Rad2Deg, 0f);
                return;
            }
            at -= turnLength;

            if (at < length)
            {
                GetCablePose(length - at, out Vector3 cable, out Quaternion up); // down
                position = cable + up * (across * 2f);
                heading = up * Quaternion.Euler(0f, 180f, 0f);
                return;
            }
            at -= length;

            {
                GetCablePose(0f, out Vector3 bottom, out Quaternion up);
                float angle = at / turnRadius;
                position = bottom + up * (across + across * Mathf.Cos(angle) - Vector3.forward * (turnRadius * Mathf.Sin(angle)));
                heading = up * Quaternion.Euler(0f, 180f + side * angle * Mathf.Rad2Deg, 0f);
            }
        }

        /// <summary>The up cable at 'at' metres, and a level heading uphill (averaged over 4 m, so chairs turn smoothly).</summary>
        private void GetCablePose(float at, out Vector3 position, out Quaternion heading)
        {
            route.Evaluate(at, out position, out Vector3 forward);
            route.Evaluate(at - 2f, out Vector3 behind, out _);
            route.Evaluate(at + 2f, out Vector3 ahead, out _);

            Vector3 along = ahead - behind;
            along.y = 0f;
            heading = Quaternion.LookRotation(along.sqrMagnitude > 0.0001f ? along : forward, Vector3.up);
        }

        /// <summary>How far along the up cable is closest to a point, seen from above.</summary>
        private float NearestDistance(Vector3 point)
        {
            float best = 0f;
            float bestSqr = float.MaxValue;
            for (float at = 0f; at <= route.TotalLength; at += 0.25f)
            {
                route.Evaluate(at, out Vector3 cable, out _);
                float dx = cable.x - point.x, dz = cable.z - point.z;
                float sqr = dx * dx + dz * dz;
                if (sqr >= bestSqr) continue;
                bestSqr = sqr;
                best = at;
            }
            return best;
        }

        private static Vector3 SnapToGround(Vector3 point)
        {
            return Physics.Raycast(point + Vector3.up * 2f, Vector3.down, out RaycastHit hit, 15f,
                                   Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                ? hit.point
                : point;
        }

        #endregion

        // Scene view: the down cable, and where the player gets off.
        private void OnDrawGizmos()
        {
            if (route == null || !route.IsValid) return;

            Gizmos.color = new Color(0.6f, 0.6f, 0.6f);
            Vector3 previous = Vector3.zero;
            int steps = Mathf.Clamp(Mathf.CeilToInt(route.TotalLength / 5f), 2, 200);
            for (int i = 0; i <= steps; i++)
            {
                GetCablePose(route.TotalLength * i / steps, out Vector3 cable, out Quaternion up);
                Vector3 down = cable + up * new Vector3(downCableOffset, 0f, 0f);
                if (i > 0) Gizmos.DrawLine(previous, down);
                previous = down;
            }

            if (stepOffSpot != null)
            {
                Gizmos.color = Color.yellow;
                Gizmos.DrawWireSphere(stepOffSpot.position, 0.4f);
                Gizmos.DrawLine(stepOffSpot.position, stepOffSpot.position + stepOffSpot.forward * 1.5f);
            }

#if UNITY_EDITOR
            route.Evaluate(route.TotalLength, out Vector3 end, out _);
            UnityEditor.Handles.Label(end + Vector3.up * 2f,
                $"Lift top - {route.TotalLength:0} m, ride ~{route.TotalLength / speed:0} s");
#endif
        }
    }
}