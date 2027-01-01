// SkiRunMover.cs
// Location: Assets/Scripts/World/Skiing/SkiRunMover.cs
//
// Carries the player down a ski run. Same idea as RiverCraftMover (the paddle
// board), with three additions: it follows the snow surface, it can leave the
// ground (jumps), and it fades back to the top by itself at the end.
// No Rigidbody, so the skier can't fall over, get stuck or leave the run.
//
// It has its own small life cycle:
//   Ready     - skis wait at the top. SkiLaunchPoint offers "Put on skis".
//   Skiing    - gliding down; the player steers and jumps.
//   Finishing - last few metres, screen fading out.
//   Returning - screen is black: player and skis are moved back to the top.
//
// This class does NOT read input. SkiingState calls SetSteerInput() and
// RequestJump(), so movement and input stay separate (Single Responsibility).
//
// UPDATED (1 Jan 2027, first playtest): changes marked "NEW (fix)".
//   - A missing SkiLaunchPoint is added automatically, with a warning. Without
//     it the "Put on skis" prompt can never show, and nothing said why.
//   - Ski models from an asset pack keep the direction they have in the Scene
//     view. Before, their own rotation was overwritten when Play started.
//   - Logs where the skis are waiting, to check against where you're standing.
//
// UPDATED (1 Jan 2027, skiing pose): changes marked "NEW (pose)".
//   - Lean, SnowTilt and SkiRotation let SkierPose match the body to the skis.
//
// UPDATED (1 Jan 2027, snow spray and sound): changes marked "NEW (effects)".
//   - IsMoving, Speed and Speed01 tell SkiSpray and SkiSound how hard to work.
//     This class still knows nothing about particles or audio.
//
// UPDATED (1 Jan 2027, speed control): changes marked "NEW (speed)".
//   - SetSpeedInput(): forward = tuck (faster), back = brake (slower). Let go and
//     the skier eases back to Run Speed. Braking never stops them completely.
//   - Tuck, Brake and Edging tell the pose, spray and sound what's happening.
//   - The slow-down before the end now always fits the space left, however fast
//     the skier arrives.
//
// SETUP:
//   Ski_Run_01            <- empty + PathRoute (UNTICK Loop). 5-10 child empties
//                            down the middle of the slope, top to bottom, on the snow.
//   Skis                  <- empty, scale (1,1,1) + SkiRunMover + SkiLaunchPoint
//     Visual              <- empty, scale (1,1,1). Drag into 'Ski Visual'
//       Ski_L             <- cube, scale (0.1, 0.03, 1.7), position (-0.15, 0.03, 0), no collider
//       Ski_R             <- cube, same scale, position (0.15, 0.03, 0), no collider
//     (or drag in a ski model instead of the cubes, tips pointing down the run)
//   Ski_ReturnSpot        <- optional empty at the top, blue arrow = way to face
//   The snow mesh needs a Mesh Collider. The skis snap to the top when Play starts.

using System.Collections;
using UnityEngine;
using RelaxingDrive.UI; // ScreenFadeUI

namespace RelaxingDrive.World
{
    public class SkiRunMover : MonoBehaviour
    {
        public enum SkiMode { Ready, Skiing, Finishing, Returning }

        [Header("References (auto-found if left empty)")]
        [Tooltip("The run's centre line. A PathRoute with Loop UNTICKED, points from top to bottom.")]
        [SerializeField] private PathRoute route;
        [SerializeField] private ScreenFadeUI screenFade;
        [Tooltip("Child holding the ski models. It tilts to the slope and turns into carves.")]
        [SerializeField] private Transform skiVisual;
        [Tooltip("Where the player stands after the run, blue arrow = way to face. Empty = beside the skis.")]
        [SerializeField] private Transform returnSpot;

        [Header("Speed (metres per second)")]
        [Tooltip("Cruising speed. 9 m/s is about 32 km/h.")]
        [SerializeField, Min(1f)] private float runSpeed = 9f;
        [Tooltip("How quickly speed builds up, and recovers after a bump.")]
        [SerializeField, Min(0.1f)] private float acceleration = 3f;
        [Tooltip("The skier slows down over this many metres before the end.")]
        [SerializeField, Min(0f)] private float slowDownLength = 25f;
        [SerializeField, Min(0.5f)] private float finishSpeed = 3f;

        [Header("Speed control (NEW)")]
        [Tooltip("Top speed in a full tuck, as a multiple of Run Speed. 1.5 = half as fast again.")]
        [SerializeField, Range(1f, 2.5f)] private float tuckSpeedFactor = 1.5f;
        [Tooltip("Slowest speed while braking, as a multiple of Run Speed. Never 0, so nobody gets stuck.")]
        [SerializeField, Range(0.15f, 1f)] private float brakeSpeedFactor = 0.35f;
        [Tooltip("How quickly the skier slows down, in metres per second, every second.")]
        [SerializeField, Min(0.5f)] private float braking = 6f;
        [Tooltip("Sideways speed while fully tucked, compared with normal. Lower = wider turns.")]
        [SerializeField, Range(0.2f, 1f)] private float tuckSteering = 0.7f;

        [Header("Steering")]
        [Tooltip("Metres from the centre line to each edge of the run.")]
        [SerializeField, Min(0.5f)] private float halfWidth = 6f;
        [Tooltip("Sideways speed at full steer, in metres per second.")]
        [SerializeField, Min(0f)] private float steerSpeed = 5f;
        [Tooltip("How quickly a turn builds up. Lower = longer, lazier carves.")]
        [SerializeField, Min(0.1f)] private float carveResponse = 4f;
        [Tooltip("How much steering works in the air. 0 = none, 1 = same as on snow.")]
        [SerializeField, Range(0f, 1f)] private float airControl = 0.4f;

        [Header("Jumping")]
        [Tooltip("Height of a normal jump above the snow, in metres.")]
        [SerializeField, Min(0f)] private float jumpHeight = 1f;
        [Tooltip("Lower = floatier. Real gravity is 9.8.")]
        [SerializeField, Min(1f)] private float gravity = 9.8f;

        [Header("Bumping a log or rock")]
        [Tooltip("Speed is multiplied by this. 0.4 = drops to 40%, then builds up again.")]
        [SerializeField, Range(0.1f, 1f)] private float bumpSpeedFactor = 0.4f;
        [Tooltip("Little hop over the obstacle, in metres.")]
        [SerializeField, Min(0f)] private float bumpHopHeight = 0.35f;

        [Header("Snow surface")]
        [Tooltip("Layers that count as snow. Leave as Everything, or pick the slope's layer if the skier climbs onto scenery.")]
        [SerializeField] private LayerMask snowLayers = ~0;
        [Tooltip("Tallest step the skier can glide up, in metres. Must be taller than one frame's climb on a ramp.")]
        [SerializeField, Min(0.1f)] private float maxStepUp = 1.2f;

        [Header("Look")]
        [SerializeField, Min(0.1f)] private float turnSmoothing = 4f;
        [Tooltip("How far the skis turn into a carve, in degrees.")]
        [SerializeField, Range(0f, 45f)] private float carveYawDegrees = 20f;
        [Tooltip("How far the skis roll onto their edges, in degrees.")]
        [SerializeField, Range(0f, 45f)] private float carveRollDegrees = 12f;
        [Tooltip("Height of the player's feet above the snow.")]
        [SerializeField, Min(0f)] private float standHeight = 0.05f;

        [Header("Back to the top")]
        [Tooltip("Shown while the screen is black. Empty = no message.")]
        [SerializeField] private string returnMessage = "Back up the hill.";
        [SerializeField, Min(0f)] private float fadeOutSeconds = 0.8f;
        [Tooltip("How long the screen stays black. Also hides the camera catching up.")]
        [SerializeField, Min(0f)] private float holdSeconds = 1f;
        [SerializeField, Min(0f)] private float fadeInSeconds = 0.8f;

        private const float SkierRadius = 0.4f;     // for hitting obstacles
        private const float GroundProbeDepth = 50f; // how far down to look for snow
        private const float BumpCooldown = 1.5f;    // one log = one bump
        private const float JumpBuffer = 0.15f;     // a press just before landing still counts

        /// <summary>Raised while the screen is black, just after the player was moved to the top.</summary>
        public event System.Action OnMovedToTop;

        /// <summary>Raised just before the screen clears. SkiingState hands back to walking here.</summary>
        public event System.Action OnRunFinished;

        private SkiMode mode = SkiMode.Ready;
        private Transform rider;

        private float distance;        // metres travelled along the run
        private float lateral;         // metres right (+) or left (-) of the centre line
        private float speed;           // current forward speed
        private float lateralSpeed;    // current sideways speed (smoothed, so turns feel like carves)
        private float steerInput;      // -1 to 1
        private float speedInput;      // NEW (speed): -1 = brake, 1 = tuck
        private float verticalSpeed;   // only used in the air
        private bool grounded = true;
        private float jumpBufferTimer;
        private float bumpTimer;
        private float lean;            // smoothed steer, visual only
        private Vector3 snowNormal = Vector3.up;
        private Quaternion visualOffset = Quaternion.identity; // NEW (fix): the ski model's own rotation

        private Vector3 returnPosition;
        private Quaternion returnRotation = Quaternion.identity;

        private readonly RaycastHit[] hits = new RaycastHit[16]; // reused every frame - no garbage
        private bool warnedNoSnow;

        public SkiMode Mode => mode;
        public bool IsReady => enabled && mode == SkiMode.Ready;
        public bool IsGrounded => grounded;
        public PathRoute Route => route;

        /// <summary>NEW (effects): gliding down the run (including the last few metres under the fade).</summary>
        public bool IsMoving => mode == SkiMode.Skiing || mode == SkiMode.Finishing;

        /// <summary>NEW (effects): forward speed in metres per second.</summary>
        public float Speed => speed;

        /// <summary>NEW (effects): forward speed as a share of Run Speed, 0 to 1.</summary>
        public float Speed01 => Mathf.Clamp01(speed / runSpeed);

        /// <summary>NEW (speed): how far into a tuck, 0 to 1 (smoothed).</summary>
        public float Tuck { get; private set; }

        /// <summary>NEW (speed): how hard the skier is braking, 0 to 1 (smoothed).</summary>
        public float Brake { get; private set; }

        /// <summary>
        /// NEW (speed): how hard the ski edges are digging in, 0 to 1 - from a carve or
        /// from braking. Braking counts for less once the skier is already going slowly.
        /// </summary>
        public float Edging
        {
            get
            {
                float stillSlowing = Mathf.InverseLerp(runSpeed * brakeSpeedFactor, runSpeed, speed);
                return Mathf.Max(Mathf.Abs(lean), Brake * Mathf.Lerp(0.25f, 1f, stillSlowing));
            }
        }

        /// <summary>NEW (pose): smoothed steering, -1 (left) to 1 (right).</summary>
        public float Lean => lean;

        /// <summary>NEW (pose): the tilt from level ground to the snow under the skis.</summary>
        public Quaternion SnowTilt { get; private set; } = Quaternion.identity;

        /// <summary>NEW (pose): which way the skis point, including slope tilt and carve.</summary>
        public Quaternion SkiRotation { get; private set; } = Quaternion.identity;

        #region Setup

        private void Awake()
        {
            if (route == null)
            {
                route = GetComponent<PathRoute>();
                if (route == null) route = FindOpenRouteInScene();
                Debug.LogWarning(route != null
                    ? $"[SkiRunMover] 'route' slot was empty - using '{route.name}'."
                    : "[SkiRunMover] 'route' slot is empty and no PathRoute with Loop unticked was found.", this);
            }

            if (screenFade == null)
            {
                screenFade = GetComponent<ScreenFadeUI>();
                if (screenFade == null) screenFade = FindFirstObjectByType<ScreenFadeUI>();
                Debug.LogWarning(screenFade != null
                    ? $"[SkiRunMover] 'screenFade' slot was empty - using '{screenFade.name}'."
                    : "[SkiRunMover] 'screenFade' slot is empty and no ScreenFadeUI found - the trip back to the top won't fade.", this);
            }

            if (skiVisual == null)
            {
                if (transform.childCount > 0) skiVisual = transform.GetChild(0);
                Debug.LogWarning(skiVisual != null
                    ? $"[SkiRunMover] 'skiVisual' slot was empty - using child '{skiVisual.name}'."
                    : "[SkiRunMover] 'skiVisual' slot is empty and there are no children - no skis will be seen.", this);
            }

            // NEW (fix): SkiLaunchPoint is what OnFootState looks for to show the prompt.
            if (GetComponent<SkiLaunchPoint>() == null)
            {
                gameObject.AddComponent<SkiLaunchPoint>();
                Debug.LogWarning($"[SkiRunMover] '{name}' had no SkiLaunchPoint, so no prompt could show - added one " +
                                 "with default settings. Add it in the Inspector to set its Range and text.", this);
            }

            if (returnSpot == null)
                Debug.LogWarning("[SkiRunMover] 'returnSpot' slot is empty - the player will come back beside the skis.", this);
        }

        // Start, not Awake: PathRoute builds its curve in its own Awake.
        private void Start()
        {
            if (route == null || !route.IsValid)
            {
                Debug.LogWarning($"[SkiRunMover] '{name}' has no valid route (needs at least 2 child points) - skiing is off.", this);
                enabled = false;
                return;
            }

            if (route.Loop)
                Debug.LogWarning($"[SkiRunMover] '{route.name}' has Loop ticked - untick it, or the run climbs back to the top.", this);

            KeepSceneLayout();
            ResetToTop();

            Debug.Log($"[SkiRunMover] '{name}' waiting at {transform.position}, run is {route.TotalLength:0} m", this);
        }

        /// <summary>
        /// NEW (fix): turn this object to face down the run while leaving the ski model
        /// exactly as it looks in the Scene view, then remember the model's rotation
        /// relative to us. Ski models come in facing all sorts of ways.
        /// </summary>
        private void KeepSceneLayout()
        {
            Vector3 modelPosition = Vector3.zero;
            Quaternion modelRotation = Quaternion.identity;
            if (skiVisual != null)
            {
                modelPosition = skiVisual.position;
                modelRotation = skiVisual.rotation;
            }

            GetRunPose(0f, out _, out Vector3 forward, out _);
            transform.rotation = Quaternion.LookRotation(forward, Vector3.up);

            if (skiVisual == null) return;
            skiVisual.SetPositionAndRotation(modelPosition, modelRotation);
            visualOffset = Quaternion.Inverse(transform.rotation) * modelRotation;
        }

        /// <summary>
        /// Skips looping routes on purpose: the balloon uses a PathRoute too, and
        /// the skis must never end up following that one.
        /// </summary>
        private static PathRoute FindOpenRouteInScene()
        {
            foreach (PathRoute candidate in FindObjectsByType<PathRoute>(FindObjectsSortMode.None))
                if (!candidate.Loop) return candidate;
            return null;
        }

        #endregion

        #region Called by SkiingState

        /// <summary>The character to carry. Placed by hand each frame, not parented (see FloatingState).</summary>
        public void SetRider(Transform newRider) => rider = newRider;

        /// <summary>Let go of the player. If that happens mid-run, the skis go back to the top.</summary>
        public void ReleaseRider()
        {
            rider = null;
            if (mode == SkiMode.Skiing) ResetToTop();
        }

        public void Launch()
        {
            if (!IsReady) return;
            ResetToTop();
            mode = SkiMode.Skiing;
        }

        /// <summary>-1 = left, 1 = right.</summary>
        public void SetSteerInput(float value) => steerInput = Mathf.Clamp(value, -1f, 1f);

        /// <summary>NEW (speed): 1 = full tuck, 0 = cruise, -1 = full brake.</summary>
        public void SetSpeedInput(float value) => speedInput = Mathf.Clamp(value, -1f, 1f);

        /// <summary>Ask for a jump. Remembered briefly, so pressing just before landing still works.</summary>
        public void RequestJump()
        {
            if (mode == SkiMode.Skiing) jumpBufferTimer = JumpBuffer;
        }

        #endregion

        #region Every frame

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return; // paused

            if (mode == SkiMode.Skiing || mode == SkiMode.Finishing) Glide(dt);

            UpdateVisual(dt);
            CarryRider();
        }

        private void Glide(float dt)
        {
            jumpBufferTimer -= dt;
            bumpTimer -= dt;

            // --- 1. Forward: ease towards the target speed. In the air there's nothing to push against. ---
            if (grounded)
            {
                float targetSpeed = GetTargetSpeed(route.TotalLength - distance);
                float change = speed > targetSpeed ? braking : acceleration;
                speed = Mathf.MoveTowards(speed, targetSpeed, change * dt);
            }
            distance = Mathf.Min(distance + speed * dt, route.TotalLength);

            // --- 2. Sideways: speed eases in and out, which is what makes it feel like a carve. ---
            float response = grounded ? carveResponse : carveResponse * airControl;
            float sideSpeed = steerSpeed * Mathf.Lerp(1f, tuckSteering, Tuck); // NEW (speed)
            lateralSpeed = Mathf.Lerp(lateralSpeed, steerInput * sideSpeed, 1f - Mathf.Exp(-response * dt));
            lateral += lateralSpeed * dt;
            if (Mathf.Abs(lateral) > halfWidth)
            {
                lateral = Mathf.Clamp(lateral, -halfWidth, halfWidth);
                lateralSpeed = 0f;
            }

            // --- 3. Where that is in the world. ---
            GetRunPose(distance, out Vector3 centre, out Vector3 forward, out float slope);
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            Vector3 from = transform.position;
            Vector3 next = centre + right * lateral;
            next.y = from.y;

            // How fast the run itself drops. Jumps are added ON TOP of this, so a
            // 1 m jump is 1 m above the snow on a gentle slope and on a steep one.
            float slopeSpeed = slope * speed;

            // --- 4. Leaving the ground: the player's jump, then any ramp we just crossed. ---
            if (jumpBufferTimer > 0f && grounded && mode == SkiMode.Skiing)
            {
                jumpBufferTimer = 0f;
                TakeOff(jumpHeight, slopeSpeed);
            }

            SkiRamp ramp = SkiRamp.FindCrossed(from, next);
            if (ramp != null) TakeOff(ramp.LaunchHeight, slopeSpeed);

            // --- 5. Up and down. ---
            float snowY = FindSnow(next, from.y, centre.y, out Vector3 normal);
            snowNormal = Vector3.Slerp(snowNormal, normal, 1f - Mathf.Exp(-8f * dt));

            if (grounded)
            {
                // The snow fell away much faster than we moved (an edge, not a slope):
                // glide off it instead of snapping down.
                float moved = new Vector2(next.x - from.x, next.z - from.z).magnitude;
                if (from.y - snowY > moved * 1.5f + 0.15f)
                {
                    grounded = false;
                    verticalSpeed = slopeSpeed;
                }
                else
                {
                    next.y = snowY;
                }
            }

            if (!grounded)
            {
                next.y = from.y + verticalSpeed * dt - 0.5f * gravity * dt * dt;
                verticalSpeed -= gravity * dt;

                if (next.y <= snowY)
                {
                    next.y = snowY;
                    // Only land while coming DOWN relative to the slope, so a jump
                    // isn't cancelled on its very first frame.
                    if (verticalSpeed <= slopeSpeed) grounded = true;
                }
            }

            transform.position = next;
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(forward, Vector3.up),
                                                  1f - Mathf.Exp(-turnSmoothing * dt));

            // --- 6. Logs and rocks: slow down and hop over, never a crash. ---
            if (mode == SkiMode.Skiing && bumpTimer <= 0f && SkiObstacle.FindHit(next, SkierRadius) != null)
            {
                bumpTimer = BumpCooldown;
                speed *= bumpSpeedFactor;
                TakeOff(bumpHopHeight, slope * speed);
            }

            // --- 7. Nearly there: start the fade while still gliding. ---
            if (mode == SkiMode.Skiing && route.TotalLength - distance <= Mathf.Max(finishSpeed, speed) * fadeOutSeconds)
                StartCoroutine(ReturnToTop());
        }

        /// <summary>
        /// NEW (speed): the speed the player is asking for, held back near the end of the run.
        /// From v² = u² + 2as: the fastest we can go now and still slow to finishSpeed in
        /// the metres that are left.
        /// </summary>
        private float GetTargetSpeed(float remaining)
        {
            float wanted = speedInput >= 0f
                ? runSpeed * Mathf.Lerp(1f, tuckSpeedFactor, speedInput)
                : runSpeed * Mathf.Lerp(1f, brakeSpeedFactor, -speedInput);

            float end = Mathf.Min(finishSpeed, wanted);
            float runOut = slowDownLength > 0f ? Mathf.Clamp01(remaining / slowDownLength) : 1f;
            float gentle = Mathf.Lerp(end, wanted, runOut);
            float canStillStop = Mathf.Sqrt(end * end + 2f * braking * 0.8f * Mathf.Max(0f, remaining - end * fadeOutSeconds));
            return Mathf.Min(gentle, canStillStop);
        }

        /// <summary>
        /// Leave the ground with enough speed to rise 'height' metres above the slope.
        /// From v² = 2gh: the launch speed needed to reach height h under gravity g.
        /// </summary>
        private void TakeOff(float height, float slopeSpeed)
        {
            float launchSpeed = slopeSpeed + Mathf.Sqrt(2f * gravity * height);

            // Jumping right on a ramp's lip: keep whichever is stronger.
            verticalSpeed = grounded ? launchSpeed : Mathf.Max(verticalSpeed, launchSpeed);
            grounded = false;
        }

        private void UpdateVisual(float dt)
        {
            lean = Mathf.Lerp(lean, steerInput, 1f - Mathf.Exp(-5f * dt));

            // NEW (speed): only while the player is in control, so the pose settles at the end.
            float control = mode == SkiMode.Skiing ? speedInput : 0f;
            float ease = 1f - Mathf.Exp(-6f * dt);
            Tuck = Mathf.Lerp(Tuck, Mathf.Max(0f, control), ease);
            Brake = Mathf.Lerp(Brake, Mathf.Max(0f, -control), ease);

            // Only the skis tilt with the slope and carve. The root stays upright,
            // so the rider and the camera do too.
            Quaternion tilt = Quaternion.FromToRotation(Vector3.up, snowNormal);
            Quaternion carve = Quaternion.Euler(0f, lean * carveYawDegrees, -lean * carveRollDegrees);
            SnowTilt = tilt;                                 // NEW (pose)
            SkiRotation = tilt * transform.rotation * carve; // NEW (pose)

            if (skiVisual != null)
                skiVisual.rotation = SkiRotation * visualOffset; // NEW (fix): visualOffset
        }

        private void CarryRider()
        {
            if (rider == null) return;

            if (mode == SkiMode.Returning)
                rider.SetPositionAndRotation(returnPosition, returnRotation);
            else
                rider.SetPositionAndRotation(transform.position + Vector3.up * standHeight, transform.rotation);
        }

        #endregion

        #region Back to the top

        private IEnumerator ReturnToTop()
        {
            mode = SkiMode.Finishing; // Glide() keeps running under the fade
            steerInput = 0f;
            speedInput = 0f;

            if (screenFade != null)
            {
                screenFade.SetMessage(returnMessage);
                yield return screenFade.FadeTo(1f, fadeOutSeconds);
            }

            // Screen is black - move everything where nobody can see it happen.
            ResetToTop();
            mode = SkiMode.Returning;
            FindReturnPose();
            CarryRider();
            OnMovedToTop?.Invoke();

            if (holdSeconds > 0f) yield return new WaitForSeconds(holdSeconds);

            OnRunFinished?.Invoke(); // SkiingState -> OnFootState

            if (screenFade != null)
            {
                yield return screenFade.FadeTo(0f, fadeInSeconds);
                screenFade.SetMessage("");
            }

            mode = SkiMode.Ready; // only now is "Put on skis" offered again
        }

        private void ResetToTop()
        {
            distance = 0f;
            lateral = 0f;
            speed = 0f;
            lateralSpeed = 0f;
            steerInput = 0f;
            speedInput = 0f;
            Tuck = 0f;
            Brake = 0f;
            verticalSpeed = 0f;
            jumpBufferTimer = 0f;
            bumpTimer = 0f;
            lean = 0f;
            grounded = true;
            mode = SkiMode.Ready;

            GetRunPose(0f, out Vector3 start, out Vector3 forward, out _);
            start.y = FindSnow(start, start.y, start.y, out snowNormal);
            transform.SetPositionAndRotation(start, Quaternion.LookRotation(forward, Vector3.up));
        }

        private void FindReturnPose()
        {
            if (returnSpot != null)
            {
                returnPosition = returnSpot.position;
                Vector3 facing = returnSpot.forward;
                facing.y = 0f;
                returnRotation = facing.sqrMagnitude > 0.0001f
                    ? Quaternion.LookRotation(facing, Vector3.up)
                    : transform.rotation;
            }
            else
            {
                returnPosition = transform.position + transform.right * 1.5f;
                returnRotation = transform.rotation;
            }

            returnPosition.y = FindSnow(returnPosition, returnPosition.y, returnPosition.y, out _);
        }

        private void OnDisable()
        {
            // Turning this off stops the coroutine - never leave the screen black.
            bool fading = mode == SkiMode.Finishing || mode == SkiMode.Returning;
            if (fading && screenFade != null) screenFade.HideImmediately();
        }

        #endregion

        #region Path and snow

        /// <summary>
        /// Centre of the run, flat direction, and slope (metres of height per metre
        /// forward; negative = downhill). Measured 2 m either side and averaged, so the
        /// direction changes smoothly - otherwise a skier far from the centre line
        /// would twitch sideways at every joint in the curve.
        /// </summary>
        private void GetRunPose(float at, out Vector3 centre, out Vector3 forward, out float slope)
        {
            route.Evaluate(at, out centre, out Vector3 fallback);
            route.Evaluate(at - 2f, out Vector3 behind, out _);
            route.Evaluate(at + 2f, out Vector3 ahead, out _);

            Vector3 along = ahead - behind;
            float rise = along.y;
            along.y = 0f;
            float flat = along.magnitude;

            forward = flat > 0.01f ? along / flat : fallback;
            slope = flat > 0.01f ? rise / flat : 0f;
        }

        /// <summary>
        /// Height of the snow under 'point'. Looks down from a little above the skier:
        /// high enough to glide up a ramp, low enough to ignore tree branches overhead.
        /// </summary>
        private float FindSnow(Vector3 point, float currentY, float fallbackY, out Vector3 normal)
        {
            Vector3 origin = new Vector3(point.x, currentY + maxStepUp, point.z);
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, hits, maxStepUp + GroundProbeDepth,
                                                snowLayers, QueryTriggerInteraction.Ignore);

            float best = float.MaxValue;
            float y = fallbackY;
            normal = Vector3.up;

            // Results aren't sorted - keep the closest (highest) one that is really snow.
            for (int i = 0; i < count; i++)
            {
                if (hits[i].distance >= best || !IsSnow(hits[i].collider)) continue;
                best = hits[i].distance;
                y = hits[i].point.y;
                normal = hits[i].normal;
            }

            if (best == float.MaxValue && !warnedNoSnow)
            {
                warnedNoSnow = true;
                Debug.LogWarning($"[SkiRunMover] No snow found under {point} - following the path height instead. " +
                                 "Check the slope has a Mesh Collider, its layer is in 'Snow Layers', " +
                                 "and the route points sit on the surface.", this);
            }
            return y;
        }

        /// <summary>Skis, the player, obstacles and pickups are never "ground".</summary>
        private bool IsSnow(Collider candidate)
        {
            Transform t = candidate.transform;
            if (t.IsChildOf(transform)) return false;
            if (rider != null && t.IsChildOf(rider)) return false;
            if (candidate.GetComponentInParent<SkiObstacle>() != null) return false;
            return candidate.GetComponentInParent<CollectiblePickup>() == null;
        }

        #endregion

        // Scene view: the two edges of the run, and how long it takes.
        private void OnDrawGizmos()
        {
            if (route == null || !route.IsValid) return;

            Gizmos.color = new Color(0.4f, 0.8f, 1f, 0.9f);
            Vector3 previousLeft = Vector3.zero, previousRight = Vector3.zero;
            int steps = Mathf.Clamp(Mathf.CeilToInt(route.TotalLength / 3f), 2, 400);

            for (int i = 0; i <= steps; i++)
            {
                GetRunPose(route.TotalLength * i / steps, out Vector3 centre, out Vector3 forward, out _);
                Vector3 side = Vector3.Cross(Vector3.up, forward) * halfWidth;
                if (i > 0)
                {
                    Gizmos.DrawLine(previousLeft, centre - side);
                    Gizmos.DrawLine(previousRight, centre + side);
                }
                previousLeft = centre - side;
                previousRight = centre + side;
            }

#if UNITY_EDITOR
            route.Evaluate(route.TotalLength, out Vector3 end, out _);
            UnityEditor.Handles.Label(end + Vector3.up * 2f,
                $"Ski run end - {route.TotalLength:0} m, ~{route.TotalLength / runSpeed:0} s");
#endif
        }
    }
}