// OnFootState.cs
// Location: Assets/Scripts/Player/OnFootState.cs
//
// UPDATED (Nov 2026, river floats): changes marked "NEW (river)".
//   - Can arrive somewhere other than next to the car (SetArrivalPoint), used
//     when stepping off a river craft at the landing.
//   - Owns BOTH on-foot interactions: entering the car and hopping on a river
//     craft. One owner for the Interact button and the prompt means they can
//     never fight. If both are in reach, the board wins (it has the smaller
//     range, so being that close is a clear signal of intent).
//
// UPDATED (Nov 2026, fuel): change marked "NEW (fuel)".
//   - A car only counts as a target while PlayerStateManager.CarEntryLocked
//     is false (FuelPump locks it while refuelling). When the lock lifts, the
//     target changes to Car and the normal "Enter Car" prompt shows by itself.
//
// UPDATED (Nov 2026, balloon): changes marked "NEW (balloon)".
//   - A third on-foot interaction: climbing into a hot air balloon
//     (BalloonLaunchPoint -> PlayerStateManager.SwitchToBallooning).
//     Priority when several are in reach: board, balloon, car.
//   - Stepping out of the balloon reuses SetArrivalPoint (the balloon's step-off spot).
//
// UPDATED (Dec 2026, dialogue): changes marked "NEW (dialogue)".
//   - A fourth on-foot interaction: talking to a TalkableNPC (e.g. the shopkeeper).
//     Priority: board, balloon, NPC, car.
//   - While talking, this state stays active (no new PlayerState needed - the
//     player is still on foot, just standing still). Walking is paused, the
//     player turns to face the NPC, and Interact (E / A) advances the
//     conversation instead of picking a target.
//   - Because THIS class is the only thing reading Interact on foot, the press
//     that starts a conversation can never also skip its first line, and the
//     press that ends it can never instantly start it again.
//
// UPDATED (5 Dec 2026, collectibles): changes marked "NEW (pickup)".
//   - A fifth on-foot interaction: picking up a CollectiblePickup ("Pick up Feather").
//     Priority: board, balloon, pickup, NPC, car. A pickup's range is small
//     (~1.8 m), so standing that close is a clear signal of intent - same
//     reasoning as the board.
//   - The prompt refreshes when you move from one pickup straight to another
//     (same target type, different item), so the text never goes stale.
//   - On gamepad A is also Jump: the jump request is cleared after a pickup.
//
// UPDATED (6 Dec 2026, jump fix): changes marked "NEW (jump)".
//   - Bug: the player hopped when getting OUT of the car (gamepad).
//   - Cause: A is both Interact and Jump. The A press that got you INTO the car
//     was also read by Starter Assets as a jump. The character was switched off
//     mid-jump, kept its upward speed while hidden, and finished the hop the
//     moment it was switched back on beside the car.
//   - Fix, part 1 (code): ClearJumpRequest() runs whenever THIS state uses an
//     Interact press, plus on Enter and Exit.
//   - Fix, part 2 (Project Settings): PlayerStateManager must run BEFORE
//     ThirdPersonController each frame, otherwise Starter Assets has already
//     jumped by the time we clear the request. Set in
//     [DefaultExecutionOrder(-50)] on the PlayerStateManager class.
//
// UPDATED (6 Dec 2026, spin fix): ResetStarterInputs() on Enter and Exit zeroes
//   move / look / sprint / jump, so stale input from before the car can't make
//   the camera or player spin after getting out.
//
// UPDATED (6 Dec 2026, hop fix): changes marked "NEW (hop fix)".
//   - A small hop remained when getting out of the car. Two causes covered:
//     1. The exit spot used the car's pivot height, so the player appeared a
//        little above/inside the ground and dropped/popped. SnapToGround() now
//        puts their feet on the ground.
//     2. The A press used to get out could still reach Starter Assets a frame
//        later. Jumps are now ignored for 0.3 s after arriving on foot.
//
// UPDATED (20 Dec 2026, car swap): changes marked "NEW (swap)".
//   - Any car with a DrivableVehicle can be the Car target, not just the car
//     you got out of. The nearest one in reach wins (DrivableVehicle.FindInRange).
//   - The prompt uses the car's own text: "Drive Pickup", or "Enter Car" for a
//     car with no Display Name (e.g. the muscle car).
//   - Walking from one car straight to another refreshes the prompt (same idea
//     as pickups).
//   - Getting in calls PlayerStateManager.SwitchToDriving(vehicle), which swaps
//     the active car if needed. The reach (was carInteractionRange = 5) now
//     lives on each DrivableVehicle.
//
// UPDATED (1 Jan 2027, skiing): changes marked "NEW (ski)".
//   - A sixth on-foot interaction: putting on skis
//     (SkiLaunchPoint -> PlayerStateManager.SwitchToSkiing).
//     Priority: board, balloon, skis, pickup, NPC, car.
//
// UPDATED (1 Jan 2027, chairlift): changes marked "NEW (lift)".
//   - A seventh on-foot interaction: riding the chairlift
//     (ChairliftBoardingPoint -> PlayerStateManager.SwitchToChairlift).
//     Priority: board, balloon, skis, lift, pickup, NPC, car.
//
// UPDATED (1 Jan 2027, fast travel): changes marked "NEW (travel)".
//   - An eighth on-foot interaction: fast travel (FastTravelPoint.Travel).
//     Priority: board, balloon, skis, lift, pickup, NPC, fast travel, car.
//   - While the screen is black the player is held still by zeroing their input
//     every frame. ThirdPersonController stays ON, because it also turns the
//     camera to face the right way after arriving.
using UnityEngine;
using RelaxingDrive.Core;  // NEW (dialogue): DialogueManager
using RelaxingDrive.World;
using StarterAssets;

namespace RelaxingDrive.Player
{
    /// <summary>
    /// State when player is walking around (not in car).
    /// Handles character controller movement and interaction detection.
    /// Shows an input-aware "[E] / (A) Enter Car", "Drive Pickup", "Hop on board",
    /// "Climb in", "Put on skis", "Talk", "Travel to ..." or "Pick up ..." prompt.
    ///
    /// Supports two walking-controller paths:
    /// - Starter Assets ThirdPersonController (RCC/Steam scene) - that component
    ///   owns its own movement, input, animation, and Cinemachine camera target.
    ///   This state only handles interactions and the camera handoff.
    /// - Legacy hand-rolled CharacterController movement (PolyStang/Itch scene) -
    ///   unchanged, drives movement itself and uses FollowCamera.
    ///
    /// Interactions use the Interact action (E / gamepad A) via PlayerInputReader.
    /// </summary>
    public class OnFootState : PlayerState
    {
        // NEW (river / balloon / dialogue / pickup / ski / lift / travel): what the Interact button would do right now.
        private enum PromptTarget { None, Car, Board, Balloon, Talk, Pickup, Skis, Lift, Travel }

        // NEW (river): camera tilt (degrees down) when arriving somewhere, e.g. off the SUP.
        // Matches FloatingState's default view so the hand-off feels continuous.
        private const float ArrivalCameraPitch = 12f;

        private CharacterController characterController;
        private PlayerInteractionDetector interactionDetector;
        private UI.InteractionPromptUI interactionPrompt;
        private bool usesExternalController;

        // Movement settings (legacy path only)
        private float moveSpeed = 5f;
        private float turnSpeed = 10f;
        private float gravity = -9.81f;
        private Vector3 velocity;

        // NEW (swap): car in reach (any DrivableVehicle), and the one the prompt currently names.
        // Reach is set per car on DrivableVehicle (default 5 m, same as the old carInteractionRange).
        private DrivableVehicle nearbyVehicle;
        private DrivableVehicle promptedVehicle;

        // NEW (river / balloon / ski): current interaction target and the ride in reach (if any)
        private PromptTarget currentTarget = PromptTarget.None;
        private RiverLaunchPoint nearbyLaunch;
        private BalloonLaunchPoint nearbyBalloon; // NEW (balloon)
        private SkiLaunchPoint nearbySkis;        // NEW (ski)
        private ChairliftBoardingPoint nearbyLift; // NEW (lift)

        // NEW (travel): fast travel point in reach, the one the prompt currently names,
        // and whether we're holding the player still for a trip.
        private FastTravelPoint nearbyTravel;
        private FastTravelPoint promptedTravel;
        private bool isTravelling;

        // NEW (dialogue): NPC in reach, and conversation state
        private TalkableNPC nearbyNpc;
        private bool isTalking;

        // NEW (pickup): collectible in reach, and the one the prompt currently names
        private CollectiblePickup nearbyPickup;
        private CollectiblePickup promptedPickup;

        // NEW (dialogue): Starter Assets pieces paused while talking (found on first use)
        private ThirdPersonController walkController;
        private StarterAssetsInputs starterInputs;
        private Animator animator;

        // NEW (hop fix): jumps are ignored until this time after arriving on foot
        private const float JumpGuardSeconds = 0.3f;
        private float jumpGuardUntil;

        // NEW (hop fix): reused buffer for the ground check beside the car (no garbage)
        private readonly RaycastHit[] groundHits = new RaycastHit[8];

        // NEW (river): one-off arrival point instead of "next to the car"
        private bool hasArrivalPoint;
        private Vector3 arrivalPosition;
        private Quaternion arrivalRotation;

        public OnFootState(PlayerStateManager manager) : base(manager) { }

        /// <summary>
        /// NEW (river): the next Enter() places the player here instead of beside the car.
        /// Used once, then forgotten. Also used by the balloon's step-off spot, the skis and fast travel.
        /// </summary>
        public void SetArrivalPoint(Vector3 position, Quaternion rotation)
        {
            hasArrivalPoint = true;
            arrivalPosition = position;
            arrivalRotation = rotation;
        }

        public override void Enter()
        {
            Debug.Log("[OnFootState] ========== ENTERING ON FOOT STATE ==========");

            // This state object is REUSED every time, so reset per-visit fields.
            // Otherwise the old target is still set, nothing looks "changed",
            // and the prompt never shows.
            currentTarget = PromptTarget.None;
            nearbyLaunch = null;
            nearbyBalloon = null; // NEW (balloon)
            nearbySkis = null;    // NEW (ski)
            nearbyLift = null;    // NEW (lift)
            nearbyNpc = null;     // NEW (dialogue)
            isTalking = false;    // NEW (dialogue)
            nearbyPickup = null;  // NEW (pickup)
            promptedPickup = null; // NEW (pickup)
            nearbyVehicle = null;   // NEW (swap)
            promptedVehicle = null; // NEW (swap)
            nearbyTravel = null;    // NEW (travel)
            promptedTravel = null;  // NEW (travel)

            // NEW (travel): a trip re-enters this state to move the player. The screen is
            // still black at that moment, so keep holding them still until it finishes.
            isTravelling = FastTravelPoint.IsTravelling;

            // Detect which walking controller this scene's playerCharacter uses.
            // Starter Assets' ThirdPersonController owns its own CharacterController,
            // input, and animation - we just activate it. The legacy path (Itch/PolyStang)
            // has none of that and needs the manual setup below.
            usesExternalController = stateManager.PlayerCharacter.GetComponent<ThirdPersonController>() != null;

            characterController = stateManager.PlayerCharacter.GetComponent<CharacterController>();
            if (characterController == null)
            {
                if (usesExternalController)
                {
                    Debug.LogError("[OnFootState] ThirdPersonController found but no CharacterController on the same GameObject - check the PlayerArmature prefab setup!");
                }
                else
                {
                    Debug.Log("[OnFootState] CharacterController not found - adding one");
                    characterController = stateManager.PlayerCharacter.AddComponent<CharacterController>();
                    characterController.height = 2f;
                    characterController.radius = 0.5f;
                    characterController.center = new Vector3(0f, 1f, 0f);
                }
            }
            else
            {
                Debug.Log($"[OnFootState] CharacterController found - Height: {characterController.height}, Radius: {characterController.radius}");
            }

            // Get interaction detector
            interactionDetector = stateManager.PlayerCharacter.GetComponent<PlayerInteractionDetector>();

            // Get interaction prompt UI
            interactionPrompt = Object.FindFirstObjectByType<UI.InteractionPromptUI>();
            if (interactionPrompt == null)
            {
                Debug.LogWarning("[OnFootState] InteractionPromptUI not found in scene!");
            }

            // NEW (river): arriving from a ride (river craft landing, balloon step-off spot or skis).
            // Otherwise (getting out of the car) -> next to the car, right side
            // for Australian driving. The CharacterController is still OFF here,
            // which is what makes setting the position directly safe.
            if (hasArrivalPoint)
            {
                stateManager.PlayerCharacter.transform.SetPositionAndRotation(arrivalPosition, arrivalRotation);
                hasArrivalPoint = false;

                // NEW (river): the walking controller remembers the camera angle from
                // BEFORE the ride, so it would swing round to that old angle (often in
                // front of the player). Point it the way the player now faces instead.
                if (usesExternalController)
                {
                    stateManager.PlayerCharacter.GetComponent<ThirdPersonController>()
                        .SetCameraAngles(arrivalRotation.eulerAngles.y, ArrivalCameraPitch);
                }
                Debug.Log($"[OnFootState] Player arrived at: {arrivalPosition}");
            }
            else
            {
                Vector3 exitPosition = stateManager.CarGameObject.transform.position +
                                      stateManager.CarGameObject.transform.right * stateManager.ExitCarOffset.x;

                // NEW (hop fix): the car's pivot isn't at road level, so the player used
                // to appear slightly above or inside the ground and visibly drop or pop
                // up - which reads as a little jump. Put their feet on the ground instead.
                exitPosition = SnapToGround(exitPosition);

                stateManager.PlayerCharacter.transform.position = exitPosition;
                Debug.Log($"[OnFootState] Player positioned at: {exitPosition}");
            }

            // Enable player character
            stateManager.PlayerCharacter.SetActive(true);
            characterController.enabled = true;
            Debug.Log($"[OnFootState] Player active: {stateManager.PlayerCharacter.activeSelf}, CharController enabled: {characterController.enabled}");

            // NEW (jump / spin fix): never arrive with old input still "held" from
            // before getting into the car (jump, stick/mouse look, movement).
            ResetStarterInputs();

            // NEW (hop fix): the A press that got us out can still reach Starter
            // Assets a frame or two later. Ignore jumps for a moment after arriving.
            jumpGuardUntil = Time.time + JumpGuardSeconds;

            // KEEP CAR VISIBLE - Just freeze it in place (harmless if already frozen)
            // 1. Freeze car physics (make Rigidbody kinematic)
            Rigidbody carRigidbody = stateManager.CarGameObject.GetComponent<Rigidbody>();
            if (carRigidbody != null)
            {
                carRigidbody.isKinematic = true;
                carRigidbody.linearVelocity = Vector3.zero;
                carRigidbody.angularVelocity = Vector3.zero;
                Debug.Log("[OnFootState] Car Rigidbody set to kinematic - physics frozen");
            }

            // 2. Disable car cameras (children of car GameObject)
            Camera[] carCameras = stateManager.CarGameObject.GetComponentsInChildren<Camera>();
            foreach (Camera cam in carCameras)
            {
                cam.enabled = false;
                Debug.Log($"[OnFootState] Disabled car camera: {cam.gameObject.name}");
            }

            // Car GameObject stays ACTIVE and VISIBLE
            Debug.Log($"[OnFootState] Car remains visible at position: {stateManager.CarGameObject.transform.position}");

            // Camera handoff: each side now owns its own camera in the RCC scene
            // (RCC's rig while driving, Starter Assets' Cinemachine rig while on
            // foot) - turn the vehicle's camera off here (no-op for PolyStang,
            // which has none) and turn the walking camera on if this controller
            // has one. Falls back to FollowCamera for the legacy path.
            stateManager.VehicleController?.SetOwnCameraActive(false);

            if (usesExternalController && stateManager.WalkingCameraObject != null)
            {
                stateManager.WalkingCameraObject.SetActive(true);
                Debug.Log("[OnFootState] Activated walking controller's own camera (Cinemachine)");
            }
            else if (stateManager.FollowCamera != null)
            {
                stateManager.FollowCamera.SetTarget(stateManager.PlayerCharacter.transform);
                stateManager.FollowCamera.SetOffset(stateManager.WalkingCameraOffset);
                Debug.Log($"[OnFootState] Camera target set to PlayerWalking, offset: {stateManager.WalkingCameraOffset}");
            }
            else
            {
                Debug.LogWarning("[OnFootState] No walking camera available - neither WalkingCameraObject nor FollowCamera is assigned!");
            }

            Debug.Log("[OnFootState] Walking mode active");
        }

        public override void Update()
        {
            // NEW (hop fix): just arrived - cancel any jump. PlayerStateManager runs
            // before ThirdPersonController (DefaultExecutionOrder), so this lands
            // before Starter Assets reads it.
            if (Time.time < jumpGuardUntil) ClearJumpRequest();

            // NEW (travel): behind the fade - no walking, no targets, no other interactions.
            if (isTravelling)
            {
                if (FastTravelPoint.IsTravelling)
                {
                    ResetStarterInputs();
                    return;
                }
                isTravelling = false; // trip over, carry on as normal this frame
            }

            // NEW (dialogue): mid-conversation, Interact only advances the dialogue.
            // No walking (legacy path), no target checks, no other interactions.
            if (isTalking)
            {
                UpdateTalking();
                return;
            }

            // Starter Assets' ThirdPersonController drives its own movement, gravity,
            // jumping, and camera-target rotation in its own Update()/LateUpdate() -
            // nothing for this state to do there. The legacy path still needs it.
            if (!usesExternalController)
            {
                HandleMovement();
            }

            UpdateInteractionTarget();
            HandleInteraction();
        }

        /// <summary>
        /// LEGACY PATH ONLY (itch.io / PolyStang scene). Never runs in the Steam scene,
        /// where Starter Assets handles walking. Still uses legacy Input.GetAxis -
        /// to be removed with the legacy path in Story #6 clean-up.
        /// </summary>
        private void HandleMovement()
        {
            // Get input
            float horizontal = Input.GetAxis("Horizontal");
            float vertical = Input.GetAxis("Vertical");

            // Get camera reference
            Camera mainCamera = Camera.main;
            if (mainCamera == null)
            {
                Debug.LogError("[OnFootState] No main camera found! Make sure camera has 'MainCamera' tag!");
                return;
            }

            // Calculate movement direction RELATIVE TO CAMERA
            Vector3 cameraForward = mainCamera.transform.forward;
            Vector3 cameraRight = mainCamera.transform.right;

            // Flatten camera vectors to horizontal plane (ignore Y)
            cameraForward.y = 0f;
            cameraRight.y = 0f;
            cameraForward.Normalize();
            cameraRight.Normalize();

            // Build movement direction
            Vector3 moveDirection = (cameraForward * vertical + cameraRight * horizontal).normalized;

            if (moveDirection.magnitude >= 0.1f)
            {
                // Rotate player to face movement direction
                Quaternion targetRotation = Quaternion.LookRotation(moveDirection);
                stateManager.PlayerCharacter.transform.rotation =
                    Quaternion.Slerp(stateManager.PlayerCharacter.transform.rotation,
                                    targetRotation,
                                    turnSpeed * Time.deltaTime);

                // Move player
                Vector3 movement = moveDirection * moveSpeed * Time.deltaTime;
                characterController.Move(movement);
            }

            // Apply gravity
            velocity.y += gravity * Time.deltaTime;
            characterController.Move(velocity * Time.deltaTime);

            // Reset vertical velocity if grounded
            if (characterController.isGrounded && velocity.y < 0)
            {
                velocity.y = -2f;
            }
        }

        /// <summary>
        /// NEW (river / balloon / dialogue / pickup / swap / ski / lift / travel): works out what Interact would
        /// do right now (board, balloon, skis, lift, pickup, NPC, fast travel, car or nothing) and only touches
        /// the prompt when that changes. The more specific, closer-range things win.
        /// </summary>
        private void UpdateInteractionTarget()
        {
            Vector3 playerPosition = stateManager.PlayerCharacter.transform.position;

            nearbyLaunch = RiverLaunchPoint.FindInRange(playerPosition);
            nearbyBalloon = BalloonLaunchPoint.FindInRange(playerPosition); // NEW (balloon)
            nearbySkis = SkiLaunchPoint.FindInRange(playerPosition);        // NEW (ski)
            nearbyLift = ChairliftBoardingPoint.FindInRange(playerPosition); // NEW (lift)
            nearbyPickup = CollectiblePickup.FindInRange(playerPosition);   // NEW (pickup)
            nearbyNpc = TalkableNPC.FindInRange(playerPosition);            // NEW (dialogue)
            nearbyTravel = FastTravelPoint.FindInRange(playerPosition);     // NEW (travel)
            nearbyVehicle = DrivableVehicle.FindInRange(playerPosition);    // NEW (swap): any car, not just the last one

            // NEW (fuel): while a car is refuelling, no car is a target - no prompt, no entry.
            bool carAvailable = nearbyVehicle != null && !stateManager.CarEntryLocked;

            PromptTarget target =
                nearbyLaunch != null ? PromptTarget.Board :
                nearbyBalloon != null ? PromptTarget.Balloon : // NEW (balloon)
                nearbySkis != null ? PromptTarget.Skis :       // NEW (ski)
                nearbyLift != null ? PromptTarget.Lift :       // NEW (lift)
                nearbyPickup != null ? PromptTarget.Pickup :   // NEW (pickup)
                nearbyNpc != null ? PromptTarget.Talk :        // NEW (dialogue)
                nearbyTravel != null ? PromptTarget.Travel :   // NEW (travel)
                carAvailable ? PromptTarget.Car :
                PromptTarget.None;

            // NEW (pickup): walking from one pickup straight to another keeps the same
            // target TYPE, but the prompt text ("Pick up Feather" -> "Pick up Gum nut")
            // must still change - so a different pickup also counts as a change.
            bool pickupChanged = target == PromptTarget.Pickup && nearbyPickup != promptedPickup;

            // NEW (swap): same for cars ("Enter Car" -> "Drive Pickup").
            bool vehicleChanged = target == PromptTarget.Car && nearbyVehicle != promptedVehicle;

            // NEW (travel): same for two fast travel points side by side.
            bool travelChanged = target == PromptTarget.Travel && nearbyTravel != promptedTravel;

            if (target == currentTarget && !pickupChanged && !vehicleChanged && !travelChanged) return;
            currentTarget = target;
            promptedPickup = target == PromptTarget.Pickup ? nearbyPickup : null; // NEW (pickup)
            promptedVehicle = target == PromptTarget.Car ? nearbyVehicle : null;  // NEW (swap)
            promptedTravel = target == PromptTarget.Travel ? nearbyTravel : null; // NEW (travel)

            switch (target)
            {
                case PromptTarget.Board:   ShowPrompt(nearbyLaunch.PromptText); break;
                case PromptTarget.Balloon: ShowPrompt(nearbyBalloon.PromptText); break; // NEW (balloon)
                case PromptTarget.Skis:    ShowPrompt(nearbySkis.PromptText); break;    // NEW (ski)
                case PromptTarget.Lift:    ShowPrompt(nearbyLift.PromptText); break;    // NEW (lift)
                case PromptTarget.Pickup:  ShowPrompt(nearbyPickup.PromptText); break;  // NEW (pickup)
                case PromptTarget.Talk:    ShowPrompt(nearbyNpc.PromptText); break;     // NEW (dialogue)
                case PromptTarget.Travel:  ShowPrompt(nearbyTravel.PromptText); break;  // NEW (travel)
                case PromptTarget.Car:     ShowPrompt(nearbyVehicle.PromptText); break; // NEW (swap)
                default:                   HidePrompt(); break;
            }

            Debug.Log($"[OnFootState] Interaction target → {target}" +
                      (target == PromptTarget.Car ? $" ({nearbyVehicle.name})" : ""));
        }

        /// <summary>
        /// Interact (E or gamepad A). PlayerInputReader merges keyboard and gamepad
        /// into one action, so this state doesn't care which device was used.
        /// </summary>
        private void HandleInteraction()
        {
            if (!PlayerInputReader.InteractPressedThisFrame) return;

            // NEW (jump): this press is being used for an interaction, so it must
            // not also count as a jump. Pressing A with nothing in reach is left
            // alone - that's a normal jump.
            if (currentTarget != PromptTarget.None) ClearJumpRequest();

            switch (currentTarget)
            {
                case PromptTarget.Board:
                    Debug.Log("[OnFootState] Interact pressed near board - hopping on");
                    HidePrompt();
                    stateManager.SwitchToFloating(nearbyLaunch.Craft);
                    break;

                case PromptTarget.Balloon: // NEW (balloon)
                    Debug.Log("[OnFootState] Interact pressed near balloon - climbing in");
                    HidePrompt();
                    stateManager.SwitchToBallooning(nearbyBalloon.Balloon);
                    break;

                case PromptTarget.Skis: // NEW (ski)
                    Debug.Log("[OnFootState] Interact pressed near skis - putting them on");
                    HidePrompt();
                    stateManager.SwitchToSkiing(nearbySkis.Skis);
                    break;

                case PromptTarget.Lift: // NEW (lift)
                    Debug.Log("[OnFootState] Interact pressed near chairlift - waiting for a chair");
                    HidePrompt();
                    stateManager.SwitchToChairlift(nearbyLift);
                    break;

                case PromptTarget.Pickup: // NEW (pickup)
                    Debug.Log($"[OnFootState] Interact pressed near pickup '{nearbyPickup.name}' - picking up");
                    PickUp(nearbyPickup);
                    break;

                case PromptTarget.Talk: // NEW (dialogue)
                    Debug.Log($"[OnFootState] Interact pressed near NPC '{nearbyNpc.name}' - talking");
                    StartTalking(nearbyNpc);
                    break;

                case PromptTarget.Travel: // NEW (travel)
                    Debug.Log($"[OnFootState] Interact pressed near '{nearbyTravel.name}' - fast travelling");
                    StartTravelling(nearbyTravel);
                    break;

                case PromptTarget.Car:
                    Debug.Log($"[OnFootState] Interact pressed near '{nearbyVehicle.name}' - getting in");
                    HidePrompt();
                    stateManager.SwitchToDriving(nearbyVehicle); // NEW (swap): swaps car if it's a different one
                    break;
            }
        }

        /// <summary>
        /// NEW (jump): cancel any jump Starter Assets has queued. On gamepad A is
        /// both Interact and Jump, so every A press we use for an interaction
        /// would otherwise also make the player hop.
        /// Only works if PlayerStateManager runs before ThirdPersonController
        /// (Script Execution Order) - see the header.
        /// </summary>
        private void ClearJumpRequest()
        {
            if (!usesExternalController) return;

            if (starterInputs == null) starterInputs = stateManager.PlayerCharacter.GetComponent<StarterAssetsInputs>();
            if (starterInputs != null) starterInputs.jump = false;
        }

        /// <summary>
        /// NEW (hop fix): find the ground under a point beside the car and return a
        /// position with the player's feet on it. Ray starts 2 m up and looks 5 m
        /// down. The car's own colliders and triggers are skipped. If nothing is
        /// found (e.g. parked at a cliff edge), the original point is kept.
        /// </summary>
        private Vector3 SnapToGround(Vector3 point)
        {
            Rigidbody carBody = stateManager.CarGameObject.GetComponent<Rigidbody>();
            Vector3 origin = point + Vector3.up * 2f;

            int count = Physics.RaycastNonAlloc(origin, Vector3.down, groundHits, 5f,
                                                ~0, QueryTriggerInteraction.Ignore);

            // RaycastNonAlloc results aren't sorted - take the closest valid hit.
            float best = float.MaxValue;
            Vector3 result = point;
            for (int i = 0; i < count; i++)
            {
                if (carBody != null && groundHits[i].collider.attachedRigidbody == carBody) continue;
                if (groundHits[i].distance < best)
                {
                    best = groundHits[i].distance;
                    result = groundHits[i].point;
                }
            }
            return result;
        }

        /// <summary>
        /// NEW (spin fix): zero ALL of Starter Assets' stored input, not just jump.
        /// StarterAssetsInputs only changes a value when an input event arrives.
        /// While the character is hidden (driving) its PlayerInput is off, so the
        /// "stick released / mouse stopped" event never arrives - the last look
        /// value stays stuck and the camera spins forever after getting out.
        /// Used on Enter/Exit, and every frame of a fast travel to hold the player
        /// still: in normal walking we must not wipe what the player is holding.
        /// </summary>
        private void ResetStarterInputs()
        {
            if (!usesExternalController) return;

            if (starterInputs == null) starterInputs = stateManager.PlayerCharacter.GetComponent<StarterAssetsInputs>();
            if (starterInputs == null) return;

            starterInputs.jump = false;
            starterInputs.sprint = false;
            starterInputs.move = Vector2.zero;
            starterInputs.look = Vector2.zero;
        }

        #region Fast travel (NEW)

        /// <summary>
        /// NEW (travel): start the trip and hold the player still. The point runs the
        /// fade and the move itself; Update() lets go when it says the trip is over.
        /// </summary>
        private void StartTravelling(FastTravelPoint point)
        {
            if (!point.Travel()) return;

            isTravelling = true;
            HidePrompt();
            currentTarget = PromptTarget.None; // so a prompt at the other end counts as a change
            promptedTravel = null;
            ResetStarterInputs();
        }

        #endregion

        #region Pickup (NEW)

        /// <summary>
        /// NEW (pickup): collect the item, then force the prompt to re-evaluate next
        /// frame (the pickup is now hidden, so the car or nothing becomes the target).
        /// </summary>
        private void PickUp(CollectiblePickup pickup)
        {
            pickup.Collect();

            // (Jump request already cleared in HandleInteraction - NEW (jump).)

            // FIX: hide the prompt NOW. Setting currentTarget to None alone isn't enough:
            // if nothing else is in reach, next frame's target is also None, so
            // UpdateInteractionTarget sees "no change" and never hides it.
            HidePrompt();
            currentTarget = PromptTarget.None;
            promptedPickup = null;
        }

        #endregion

        #region Dialogue (NEW)

        /// <summary>NEW (dialogue): begin a conversation, pause walking, face each other.</summary>
        private void StartTalking(TalkableNPC npc)
        {
            DialogueManager dialogue = DialogueManager.Instance;
            if (dialogue == null)
            {
                Debug.LogWarning("[OnFootState] Can't talk - no DialogueManager in the scene. " +
                                 "Add one (e.g. on your managers GameObject).");
                return;
            }

            // StartDialogue refuses empty data or a conversation already playing.
            if (!dialogue.StartDialogue(npc.Conversation)) return;

            isTalking = true;
            HidePrompt();
            SetWalkingPaused(true);

            // Face each other (Y rotation only, so nobody leans).
            Transform player = stateManager.PlayerCharacter.transform;
            Vector3 toNpc = npc.transform.position - player.position;
            toNpc.y = 0f;
            if (toNpc.sqrMagnitude > 0.0001f)
            {
                player.rotation = Quaternion.LookRotation(toNpc);
            }
            npc.FaceTowards(player.position);
        }

        /// <summary>NEW (dialogue): each frame while talking - E / A moves to the next line.</summary>
        private void UpdateTalking()
        {
            DialogueManager dialogue = DialogueManager.Instance;

            // Conversation ended by something else (or the manager was removed).
            if (dialogue == null || !dialogue.IsDialogueActive)
            {
                StopTalking();
                return;
            }

            if (!PlayerInputReader.InteractPressedThisFrame) return;

            dialogue.AdvanceDialogue();

            // That press may have been on the last line.
            if (!dialogue.IsDialogueActive)
            {
                StopTalking();
            }
        }

        /// <summary>NEW (dialogue): back to normal walking.</summary>
        private void StopTalking()
        {
            isTalking = false;
            SetWalkingPaused(false);

            // Forget the old target so the "Talk" prompt shows again next frame
            // (same reason Enter() resets it). The press that ended the conversation
            // was already used up this frame, so it can't restart it.
            currentTarget = PromptTarget.None;
        }

        /// <summary>
        /// NEW (dialogue): pause or resume Starter Assets walking.
        /// The legacy path needs nothing - Update() simply skips HandleMovement while talking.
        /// </summary>
        private void SetWalkingPaused(bool paused)
        {
            if (!usesExternalController) return;

            GameObject character = stateManager.PlayerCharacter;
            if (walkController == null) walkController = character.GetComponent<ThirdPersonController>();
            if (animator == null) animator = character.GetComponent<Animator>();

            if (paused)
            {
                // ThirdPersonController OFF = no movement, no jumping, camera holds still.
                // CharacterController stays ON so the player keeps their collision.
                if (walkController != null) walkController.enabled = false;

                // Stop the walk animation mid-stride (same as FloatingState / BallooningState).
                SetAnimatorFloat("Speed", 0f);
            }
            else
            {
                // On gamepad, Interact (A) is also Jump. Starter Assets remembers
                // every A press made while talking, so clear it or the player
                // would hop the moment the conversation ends.
                ClearJumpRequest(); // NEW (jump): shared helper

                if (walkController != null) walkController.enabled = true;
            }
        }

        // Only set parameters that exist, so a different character rig logs no warnings.
        private void SetAnimatorFloat(string parameter, float value)
        {
            if (animator == null) return;
            foreach (AnimatorControllerParameter p in animator.parameters)
            {
                if (p.name == parameter && p.type == AnimatorControllerParameterType.Float)
                {
                    animator.SetFloat(parameter, value);
                    return;
                }
            }
        }

        #endregion

        private void ShowPrompt(string actionText)
        {
            // Action text only - InteractionPromptUI adds the E / A keycap itself
            if (interactionPrompt != null) interactionPrompt.ShowPrompt(actionText);
        }

        private void HidePrompt()
        {
            if (interactionPrompt != null) interactionPrompt.HidePrompt();
        }

        public override void Exit()
        {
            Debug.Log("[OnFootState] ========== EXITING ON FOOT STATE ==========");

            // NEW (dialogue): if something forces a state change mid-conversation,
            // close the conversation and restore walking before hiding the character.
            if (isTalking)
            {
                DialogueManager dialogue = DialogueManager.Instance;
                if (dialogue != null) dialogue.EndDialogue();
                StopTalking();
            }

            // NEW (jump / spin fix): don't hide the character with input still
            // "held" - it would act on it the moment they're shown again.
            ResetStarterInputs();

            HidePrompt();
            characterController.enabled = false;
            stateManager.PlayerCharacter.SetActive(false);

            if (usesExternalController && stateManager.WalkingCameraObject != null)
            {
                stateManager.WalkingCameraObject.SetActive(false);
            }

            // FloatingState, BallooningState and SkiingState turn the character and
            // walking camera straight back on; DrivingState leaves them off.
        }
    }
}