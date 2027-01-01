// SkiingState.cs
// Location: Assets/Scripts/Player/SkiingState.cs
//
// Player state while skiing. Sits alongside DrivingState, OnFootState,
// FloatingState and BallooningState in the State pattern.
//
// Enter: pause walking, hand the character to the skis (SkiRunMover places the
//        rider every frame), reuse the walking camera with free look, go.
// Ski:   left stick / A-D steers, Space / gamepad A jumps, mouse / right stick looks.
//        Collectibles are picked up by touching them - no button at speed.
// End:   SkiRunMover fades out, moves everyone to the top, then raises
//        OnRunFinished -> back to OnFootState.
//
// UPDATED (1 Jan 2027, skiing pose): changes marked "NEW (pose)".
//   - SkierPose bends the character into a skiing pose. It replaces the Starter
//     Assets in-air animation, so the Animator now stays in its standing idle
//     for the whole run (this also stops the walking "land" sound after jumps).
//
// UPDATED (1 Jan 2027, speed control): changes marked "NEW (speed)".
//   - W / left stick up = tuck, S / left stick down = slow down.
//
// INPUT: reads Starter Assets' own move and jump values. Those actions are
// already bound for keyboard AND gamepad, so no Input Actions changes are needed.

using UnityEngine;
using RelaxingDrive.World;
using StarterAssets;

namespace RelaxingDrive.Player
{
    public class SkiingState : PlayerState
    {
        // On gamepad, A is both Interact and Jump. Ignore jumps briefly so the press
        // that put the skis on doesn't also jump (same guard as OnFootState).
        private const float JumpGuardSeconds = 0.3f;

        // NEW (speed): forward/back is ignored until the stick is pushed this far, so a
        // slightly diagonal push while steering doesn't speed up or slow down.
        private const float SpeedDeadzone = 0.3f;

        // Pickups are measured from the chest, not the feet.
        private const float ChestHeight = 1f;

        private readonly RideCameraLook cameraLook =
            new RideCameraLook(defaultPitch: 12f, minPitch: -30f, maxPitch: 60f,
                               recentreDelay: 2f, recentreSpeed: 1.5f);

        private SkiRunMover skis;
        private Transform player;
        private ThirdPersonController walkController;
        private StarterAssetsInputs inputs;
        private Transform cameraTarget;
        private Animator animator;
        private SkierPose pose; // NEW (pose)

        private float jumpGuardUntil;
        private CollectiblePickup lastPickup; // tried once, so a bad pickup can't log every frame

        public SkiingState(PlayerStateManager manager) : base(manager) { }

        /// <summary>PlayerStateManager calls this just before ChangeState.</summary>
        public void SetSkis(SkiRunMover newSkis) => skis = newSkis;

        public override void Enter()
        {
            Debug.Log("[SkiingState] ========== ENTERING SKIING STATE ==========");

            player = stateManager.PlayerCharacter.transform;

            // OnFootState.Exit hid the character - bring it back.
            stateManager.PlayerCharacter.SetActive(true);

            // 1. Pause walking. CharacterController must be OFF while the skis move the character.
            CharacterController characterController = player.GetComponent<CharacterController>();
            if (characterController != null) characterController.enabled = false;

            walkController = player.GetComponent<ThirdPersonController>();
            if (walkController != null) walkController.enabled = false;

            // 2. Standing idle.
            animator = player.GetComponent<Animator>();
            SetAnimatorFloat("Speed", 0f);
            SetAnimatorBool("Jump", false);
            SetAnimatorBool("Grounded", true);
            SetAnimatorBool("FreeFall", false);

            // 3. Input. StarterAssetsInputs keeps listening even with the walk controller off.
            inputs = player.GetComponent<StarterAssetsInputs>();
            if (inputs == null)
                Debug.LogWarning("[SkiingState] No StarterAssetsInputs on the player character - can't steer or jump.");
            jumpGuardUntil = Time.time + JumpGuardSeconds;
            lastPickup = null;

            // 4. Camera: walking (Cinemachine) camera with free look.
            cameraTarget = walkController != null && walkController.CinemachineCameraTarget != null
                ? walkController.CinemachineCameraTarget.transform
                : null;
            cameraLook.Begin(cameraTarget, inputs);

            if (stateManager.WalkingCameraObject != null)
                stateManager.WalkingCameraObject.SetActive(true);

            // 5. Off we go.
            skis.SetRider(player);
            skis.OnMovedToTop += HandleMovedToTop;
            skis.OnRunFinished += HandleRunFinished;
            skis.Launch();

            // 6. NEW (pose): bend the knees.
            FindPose();
            pose.Begin(skis);

            Debug.Log($"[SkiingState] Skiing '{skis.Route.name}'");
        }

        public override void Update()
        {
            ReadInput();

            // Camera and pickups stop once the screen is black.
            if (skis.Mode == SkiRunMover.SkiMode.Returning) return;

            cameraLook.Tick(Time.deltaTime);
            CollectNearbyPickup();
        }

        /// <summary>NEW (pose): use the SkierPose on the character, or add one and say so.</summary>
        private void FindPose()
        {
            if (pose == null) pose = player.GetComponent<SkierPose>();
            if (pose != null) return;

            pose = player.gameObject.AddComponent<SkierPose>();
            Debug.LogWarning($"[SkiingState] '{player.name}' had no SkierPose - added one with default settings. " +
                             "Add it to the character in the Inspector to tune the pose.");
        }

        private void ReadInput()
        {
            if (inputs == null) return;

            if (skis.Mode == SkiRunMover.SkiMode.Skiing)
            {
                Vector2 move = CircleToSquare(inputs.move); // NEW (speed)
                skis.SetSteerInput(move.x);

                float push = Mathf.InverseLerp(SpeedDeadzone, 1f, Mathf.Abs(move.y));
                skis.SetSpeedInput(push * Mathf.Sign(move.y));
            }

            // Starter Assets leaves 'jump' true until someone uses it, so always clear
            // it. That way holding the button never jumps twice.
            if (!inputs.jump) return;
            inputs.jump = false;
            if (Time.time >= jumpGuardUntil) skis.RequestJump();
        }

        /// <summary>
        /// NEW (speed): W + D arrives as (0.7, 0.7), because input is limited to a circle.
        /// For walking that's right; here it would make steering weaker whenever you tuck.
        /// Stretching the circle out to a square gives full steering AND full tuck.
        /// </summary>
        private static Vector2 CircleToSquare(Vector2 move)
        {
            float largest = Mathf.Max(Mathf.Abs(move.x), Mathf.Abs(move.y));
            return largest > 0.01f ? move * (move.magnitude / largest) : Vector2.zero;
        }

        /// <summary>
        /// Reuses CollectiblePickup as it is: same toast, same once-per-day rule.
        /// Its Range decides how close the skier must pass.
        /// </summary>
        private void CollectNearbyPickup()
        {
            CollectiblePickup pickup = CollectiblePickup.FindInRange(player.position + Vector3.up * ChestHeight);
            if (pickup == null || pickup == lastPickup) return;

            lastPickup = pickup;
            pickup.Collect();
        }

        /// <summary>Screen is black and the player is at the top: point the camera the way they now face.</summary>
        private void HandleMovedToTop()
        {
            if (pose != null) pose.End(); // NEW (pose): off the skis, stand normally
            cameraLook.Begin(cameraTarget, inputs);
        }

        private void HandleRunFinished()
        {
            stateManager.SwitchToOnFootAt(player.position, player.rotation);
        }

        public override void Exit()
        {
            Debug.Log("[SkiingState] ========== EXITING SKIING STATE ==========");

            if (pose != null) pose.End(); // NEW (pose)

            if (skis != null)
            {
                skis.OnMovedToTop -= HandleMovedToTop;
                skis.OnRunFinished -= HandleRunFinished;
                skis.ReleaseRider();
            }

            // OnFootState.Enter places the player and re-enables the CharacterController.
            if (walkController != null) walkController.enabled = true;

            skis = null;
        }

        #region Animator (only sets parameters that exist, so another rig logs no warnings)

        private void SetAnimatorFloat(string parameter, float value)
        {
            if (HasParameter(parameter, AnimatorControllerParameterType.Float))
                animator.SetFloat(parameter, value);
        }

        private void SetAnimatorBool(string parameter, bool value)
        {
            if (HasParameter(parameter, AnimatorControllerParameterType.Bool))
                animator.SetBool(parameter, value);
        }

        private bool HasParameter(string parameter, AnimatorControllerParameterType type)
        {
            if (animator == null) return false;
            foreach (AnimatorControllerParameter p in animator.parameters)
                if (p.name == parameter && p.type == type) return true;
            return false;
        }

        #endregion
    }
}