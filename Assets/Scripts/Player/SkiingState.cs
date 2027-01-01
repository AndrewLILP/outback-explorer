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

        private float jumpGuardUntil;
        private bool shownInAir;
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
            ShowInAir(false);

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

            Debug.Log($"[SkiingState] Skiing '{skis.Route.name}'");
        }

        public override void Update()
        {
            ReadInput();

            // Camera and pickups stop once the screen is black.
            if (skis.Mode == SkiRunMover.SkiMode.Returning) return;

            cameraLook.Tick(Time.deltaTime);
            if (skis.IsGrounded == shownInAir) ShowInAir(!skis.IsGrounded);
            CollectNearbyPickup();
        }

        private void ReadInput()
        {
            if (inputs == null) return;

            if (skis.Mode == SkiRunMover.SkiMode.Skiing) skis.SetSteerInput(inputs.move.x);

            // Starter Assets leaves 'jump' true until someone uses it, so always clear
            // it. That way holding the button never jumps twice.
            if (!inputs.jump) return;
            inputs.jump = false;
            if (Time.time >= jumpGuardUntil) skis.RequestJump();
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
            ShowInAir(false);
            cameraLook.Begin(cameraTarget, inputs);
        }

        private void HandleRunFinished()
        {
            stateManager.SwitchToOnFootAt(player.position, player.rotation);
        }

        public override void Exit()
        {
            Debug.Log("[SkiingState] ========== EXITING SKIING STATE ==========");

            ShowInAir(false);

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

        /// <summary>Borrows Starter Assets' in-air pose. Update() only calls this when it changes.</summary>
        private void ShowInAir(bool inAir)
        {
            shownInAir = inAir;
            SetAnimatorBool("Grounded", !inAir);
            SetAnimatorBool("FreeFall", inAir);
        }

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
