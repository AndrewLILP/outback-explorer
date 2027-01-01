// ChairliftState.cs
// Location: Assets/Scripts/Player/ChairliftState.cs
//
// Player state while riding the chairlift. Sits alongside DrivingState, OnFootState,
// FloatingState, BallooningState and SkiingState in the State pattern.
//
// Enter: pause walking, hand the character to the lift (it places the rider every
//        frame), reuse the walking camera with free look.
// Ride:  nothing to press. Mouse / right stick looks around at the view.
// End:   the lift raises OnRideFinished -> back to OnFootState at the top.
//
// UPDATED (1 Jan 2027, fast travel): change marked "NEW (test)".
//   - E / A is passed on to the lift, for its testing-only fast travel.

using UnityEngine;
using RelaxingDrive.World;
using StarterAssets;

namespace RelaxingDrive.Player
{
    public class ChairliftState : PlayerState
    {
        // Waits longer than the skis before recentring - this ride is for the view.
        private readonly RideCameraLook cameraLook =
            new RideCameraLook(defaultPitch: 12f, minPitch: -40f, maxPitch: 70f, recentreDelay: 8f, recentreSpeed: 0.4f);

        private ChairliftBoardingPoint boardingPoint;
        private Chairlift lift;
        private Transform player;
        private ThirdPersonController walkController;
        private StarterAssetsInputs inputs;
        private Animator animator;
        private SittingPose pose;

        public ChairliftState(PlayerStateManager manager) : base(manager) { }

        /// <summary>PlayerStateManager calls this just before ChangeState.</summary>
        public void SetBoardingPoint(ChairliftBoardingPoint point) => boardingPoint = point;

        public override void Enter()
        {
            Debug.Log("[ChairliftState] ========== ENTERING CHAIRLIFT STATE ==========");

            lift = boardingPoint.Lift;
            player = stateManager.PlayerCharacter.transform;

            // OnFootState.Exit hid the character - bring it back.
            stateManager.PlayerCharacter.SetActive(true);

            // 1. Pause walking. CharacterController must be OFF while the lift moves the character.
            CharacterController characterController = player.GetComponent<CharacterController>();
            if (characterController != null) characterController.enabled = false;

            walkController = player.GetComponent<ThirdPersonController>();
            if (walkController != null) walkController.enabled = false;
            inputs = player.GetComponent<StarterAssetsInputs>();

            // 2. Standing idle. SittingPose bends it once a chair arrives.
            animator = player.GetComponent<Animator>();
            SetAnimatorFloat("Speed", 0f);
            SetAnimatorBool("Jump", false);
            SetAnimatorBool("Grounded", true);
            SetAnimatorBool("FreeFall", false);

            // 3. Wait for a chair.
            FindPose();
            lift.OnRideFinished += HandleRideFinished;
            lift.Board(player, pose.StandingHipHeight, boardingPoint.transform.position, boardingPoint.WaitRotation);
            pose.Begin(lift);

            // 4. Camera: walking (Cinemachine) camera with free look.
            Transform cameraTarget = walkController != null && walkController.CinemachineCameraTarget != null
                ? walkController.CinemachineCameraTarget.transform
                : null;
            cameraLook.Begin(cameraTarget, inputs);

            if (stateManager.WalkingCameraObject != null)
                stateManager.WalkingCameraObject.SetActive(true);

            Debug.Log($"[ChairliftState] Waiting for a chair on '{lift.name}' (up to {lift.LongestWait:0} s)");
        }

        public override void Update()
        {
            cameraLook.Tick(Time.deltaTime);

            // NEW (test): the lift ignores this unless Fast Travel For Testing is ticked on it.
            // The press that boarded was last frame, so it can't trigger this too.
            if (PlayerInputReader.InteractPressedThisFrame) lift.TryFastTravel();
        }

        private void HandleRideFinished()
        {
            stateManager.SwitchToOnFootAt(player.position, player.rotation);
        }

        private void FindPose()
        {
            if (pose == null) pose = player.GetComponent<SittingPose>();
            if (pose != null) return;

            pose = player.gameObject.AddComponent<SittingPose>();
            Debug.LogWarning($"[ChairliftState] '{player.name}' had no SittingPose - added one with default settings. " +
                             "Add it to the character in the Inspector to tune the pose.");
        }

        public override void Exit()
        {
            Debug.Log("[ChairliftState] ========== EXITING CHAIRLIFT STATE ==========");

            if (pose != null) pose.End();

            if (lift != null)
            {
                lift.OnRideFinished -= HandleRideFinished;
                lift.ReleaseRider();
            }

            // OnFootState.Enter places the player, clears old input and re-enables the CharacterController.
            if (walkController != null) walkController.enabled = true;

            lift = null;
            boardingPoint = null;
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