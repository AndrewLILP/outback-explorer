// PlayerStateManager.cs
//
// UPDATED (Nov 2026, river floats): changes marked "NEW (river)".
//   - FloatingState added (riding a river craft)
//   - IsFloating, SwitchToFloating(craft), SwitchToOnFootAt(position, rotation)
//   - ActivePlayerTransform returns the character while floating, so VisitZones,
//     road names and sightings keep working on the river.
//
// UPDATED (Nov 2026, fuel): changes marked "NEW (fuel)".
//   - CarEntryLocked + SetCarEntryLocked(bool): FuelPump locks the car while
//     refuelling; OnFootState hides "Enter Car" and blocks entry until unlocked.
//
// UPDATED (Nov 2026, balloon): changes marked "NEW (balloon)".
//   - BallooningState added (riding the hot air balloon)
//   - IsBallooning, SwitchToBallooning(balloon)
//   - ActivePlayerTransform returns the character while ballooning, so
//     sightings work from the air.
//
// UPDATED (6 Dec 2026, jump fix): [DefaultExecutionOrder(-50)] so this runs
//   BEFORE Starter Assets' ThirdPersonController each frame (see OnFootState).
//
// UPDATED (20 Dec 2026, car swap): changes marked "NEW (swap)".
//   - The player's car can now CHANGE during play: walk up to any car with a
//     DrivableVehicle and press E / A.
//   - SetActiveVehicle(car) is the ONE place the car reference changes. It moves
//     the Player tag, re-finds the adapter, makes sure the car has a
//     DrivableVehicle (so you can walk back to it), and fires OnVehicleChanged.
//   - SwitchToDriving(DrivableVehicle) swaps cars if needed, then tells RCC the
//     new car is the player's car (RCC_SceneManager + camera target).
//   - Systems that read CarGameObject / VehicleController live (HUD, speed limit,
//     FuelPump, water respawn) follow the swap with no changes.
//
// UPDATED (1 Jan 2027, skiing): changes marked "NEW (ski)".
//   - SkiingState added (skiing down a run)
//   - IsSkiing, SwitchToSkiing(skis)
//   - ActivePlayerTransform returns the character while skiing, so animal
//     sightings work on the slope.
//
// UPDATED (1 Jan 2027, chairlift): changes marked "NEW (lift)".
//   - ChairliftState added (riding the chairlift)
//   - IsOnChairlift, SwitchToChairlift(boardingPoint)
//   - ActivePlayerTransform returns the character on the lift too, so animals
//     can be spotted from the chair.
using UnityEngine;
using RelaxingDrive.Core;
using RelaxingDrive.World; // NEW (river / balloon / swap / ski): RiverCraftMover, BalloonMover, DrivableVehicle, SkiRunMover

namespace RelaxingDrive.Player
{
    /// <summary>
    /// Manages player state transitions between Driving, OnFoot, Floating, Ballooning, Skiing and Chairlift.
    /// Implements State Pattern - delegates behavior to current state.
    /// Singleton for easy access from other systems.
    ///
    /// Depends on IVehicleController, not a concrete car type, so this works
    /// for both PolyStang (Itch scene, car placed in-scene at design time -
    /// resolved immediately) and RCC (Steam scenes, car spawned dynamically
    /// by RCC_Spawner in Start() - resolved via RCC_SceneManager.OnVehicleChanged,
    /// since Awake() runs too early to see it).
    ///
    /// Observer: raises OnStateChanged after every state change, and
    /// OnVehicleChanged when the player's car changes, so other systems
    /// can react without this class knowing they exist.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class PlayerStateManager : MonoBehaviour, IActivePlayerProvider
    {
        private static PlayerStateManager instance;
        public static PlayerStateManager Instance => instance;

        /// <summary>
        /// Fired AFTER the new state's Enter() has run, so listeners can safely
        /// check IsDriving / IsOnFoot / IsFloating / IsBallooning / IsSkiing. Passes the new state.
        /// </summary>
        public event System.Action<PlayerState> OnStateChanged;

        /// <summary>
        /// NEW (swap): fired when the player's car changes (including the very first
        /// car at scene start). Passes the new car. Fired BEFORE the player is put in
        /// it, so listeners should only reset cached car data here.
        /// </summary>
        public event System.Action<GameObject> OnVehicleChanged;

        [Header("References")]
        [Tooltip("Leave empty for RCC scenes - resolved automatically once RCC_Spawner spawns the car. Assign directly for PolyStang scenes.")]
        [SerializeField] private GameObject carGameObject;
        [SerializeField] private GameObject playerCharacter;
        [SerializeField] private FollowCamera followCamera; // PolyStang/Itch scene only - can leave empty in RCC scene
        [Tooltip("Starter Assets' MainCamera (Camera + CinemachineBrain), used only when the walking controller owns its own camera. Leave empty in scenes without it (e.g. Itch).")]
        [SerializeField] private GameObject walkingCameraObject;

        [Header("Camera Settings")]
        [SerializeField] private Vector3 drivingCameraOffset = new Vector3(0f, 3f, -7f);
        [SerializeField] private Vector3 walkingCameraOffset = new Vector3(0f, 2f, -5f);

        [Header("Player Spawn Settings")]
        [SerializeField] private Vector3 exitCarOffset = new Vector3(2f, 0f, 0f);

        [Header("Debug")]
        [SerializeField] private bool showDebugInfo = false;
        [SerializeField] private bool logStateChanges = true;

        // NEW (swap): tag used for "the car the player is driving".
        private const string PlayerTag = "Player";
        private const string ParkedTag = "Untagged";

        private PlayerState currentState;
        private DrivingState drivingState;
        private OnFootState onFootState;
        private FloatingState floatingState;     // NEW (river)
        private BallooningState ballooningState; // NEW (balloon)
        private SkiingState skiingState;         // NEW (ski)
        private ChairliftState chairliftState;   // NEW (lift)

        private IVehicleController vehicleController;
        private bool vehicleReady = false;

        public GameObject CarGameObject => carGameObject;
        public GameObject PlayerCharacter => playerCharacter;
        public FollowCamera FollowCamera => followCamera;
        public GameObject WalkingCameraObject => walkingCameraObject;
        public IVehicleController VehicleController => vehicleController;
        public Vector3 DrivingCameraOffset => drivingCameraOffset;
        public Vector3 WalkingCameraOffset => walkingCameraOffset;
        public Vector3 ExitCarOffset => exitCarOffset;

        public bool IsDriving => currentState is DrivingState;
        public bool IsOnFoot => currentState is OnFootState;
        public bool IsFloating => currentState is FloatingState;       // NEW (river)
        public bool IsBallooning => currentState is BallooningState;   // NEW (balloon)
        public bool IsSkiing => currentState is SkiingState;           // NEW (ski)
        public bool IsOnChairlift => currentState is ChairliftState;   // NEW (lift)

        // NEW (fuel): while true, the player can't get into ANY car.
        // Set by FuelPump while refuelling; could be reused later (e.g. a cutscene).
        public bool CarEntryLocked { get; private set; }

        // IActivePlayerProvider: the transform the player is currently controlling.
        // VisitZone (and later systems) ask this instead of checking states themselves.
        // Returns null before the RCC car has spawned, which VisitZone safely ignores.
        // NEW (river / balloon / ski): while floating, ballooning or skiing, the
        // character rides the craft, so it's the answer.
        // NEW (swap): reads carGameObject live, so it follows a car swap automatically.
        public Transform ActivePlayerTransform =>
            IsDriving ? (carGameObject != null ? carGameObject.transform : null) :
            (IsOnFoot || IsFloating || IsBallooning || IsSkiing || IsOnChairlift) ? (playerCharacter != null ? playerCharacter.transform : null) :
            null;

        private void Awake()
        {
            // Singleton check must happen first - no point resolving cameras
            // or vehicles on an instance we're about to destroy.
            if (instance != null && instance != this)
            {
                Destroy(gameObject);
                return;
            }
            instance = this;

            if (followCamera == null)
            {
                followCamera = Object.FindFirstObjectByType<FollowCamera>();
                if (followCamera != null)
                {
                    Debug.Log($"[PlayerStateManager] Auto-found FollowCamera on GameObject: {followCamera.gameObject.name}");
                }
                else
                {
                    // Not fatal: RCC scenes don't need FollowCamera at all now that both
                    // sides own their own camera (RCC's rig while driving, Starter Assets'
                    // Cinemachine rig while on foot). Only PolyStang/Itch-style scenes
                    // depend on FollowCamera being present.
                    Debug.Log("[PlayerStateManager] FollowCamera not found in scene - " +
                        "fine if this scene's vehicle and walking controller each own their own camera.");
                }
            }

            drivingState = new DrivingState(this);
            onFootState = new OnFootState(this);
            floatingState = new FloatingState(this);     // NEW (river)
            ballooningState = new BallooningState(this); // NEW (balloon)
            skiingState = new SkiingState(this);         // NEW (ski)
            chairliftState = new ChairliftState(this);   // NEW (lift)

            if (carGameObject != null)
            {
                // PolyStang path: car already exists in the scene right now.
                SetActiveVehicle(carGameObject); // NEW (swap): was ResolveVehicleController
                BeginDriving();
            }
            else
            {
                // RCC path: car doesn't exist yet - RCC_Spawner creates it in its
                // own Start(), which runs after this Awake(). Wait for RCC_SceneManager
                // to report the new vehicle instead of looking for it now.
                RCC_SceneManager.OnVehicleChanged += HandleRCCVehicleChanged;
                if (logStateChanges)
                    Debug.Log("[PlayerStateManager] No carGameObject assigned - waiting for RCC vehicle to spawn...");
            }
        }

        private void HandleRCCVehicleChanged()
        {
            if (RCC_SceneManager.Instance == null || RCC_SceneManager.Instance.activePlayerVehicle == null)
                return;

            // Only needed for the initial spawn. Later swaps are started by US
            // (SwitchToDriving), so we don't want RCC's event driving them too.
            RCC_SceneManager.OnVehicleChanged -= HandleRCCVehicleChanged;

            SetActiveVehicle(RCC_SceneManager.Instance.activePlayerVehicle.gameObject); // NEW (swap)
            BeginDriving();

            if (logStateChanges)
                Debug.Log($"[PlayerStateManager] RCC vehicle resolved: {carGameObject.name}");
        }

        /// <summary>
        /// NEW (swap): the ONE place the player's car changes.
        /// Does NOT change state - callers decide when the player gets in.
        /// </summary>
        private void SetActiveVehicle(GameObject car)
        {
            if (car == null) return;

            GameObject previous = carGameObject;

            // Only the car being driven carries the Player tag (SceneLoader and
            // older triggers check it). The car left behind is just a parked car.
            if (previous != null && previous != car && previous.CompareTag(PlayerTag))
                previous.tag = ParkedTag;
            car.tag = PlayerTag;

            // Set the reference BEFORE adding DrivableVehicle: its Start() checks
            // "am I the active car?" and must answer yes, or it would park itself.
            carGameObject = car;
            ResolveVehicleController(car);

            // Every car you've driven can be walked back to - including the
            // spawned muscle car, whose prefab doesn't have one.
            if (car.GetComponent<DrivableVehicle>() == null)
                car.AddComponent<DrivableVehicle>();

            if (logStateChanges)
                Debug.Log($"[PlayerStateManager] Active vehicle: {(previous != null ? previous.name : "none")} → {car.name}");

            OnVehicleChanged?.Invoke(car);
        }

        private void ResolveVehicleController(GameObject car)
        {
            vehicleController = car.GetComponent<IVehicleController>();
            if (vehicleController == null)
            {
                Debug.LogError($"[PlayerStateManager] No IVehicleController adapter found on '{car.name}'! " +
                    "Add PolyStangVehicleAdapter or RCCVehicleAdapter to the car.");
            }
        }

        /// <summary>
        /// NEW (swap): tell RCC which car the player is in, so its camera follows it
        /// and SpeedLimitRespawner / WaterRespawner / ResumeSpawnController (which ask
        /// RCC_SceneManager.activePlayerVehicle) move the right car.
        /// Must run AFTER DrivingState.Enter() has switched the RCC camera on -
        /// SetTarget starts a coroutine, and coroutines can't start on an inactive object.
        /// </summary>
        private void RegisterWithRCC(GameObject car)
        {
            RCC_CarControllerV4 rcc = car != null ? car.GetComponent<RCC_CarControllerV4>() : null;
            if (rcc == null) return; // PolyStang car - nothing to tell RCC

            RCC_SceneManager scene = RCC_SceneManager.Instance;
            if (scene == null) return;

            if (scene.activePlayerVehicle != rcc)
                RCC.RegisterPlayerVehicle(rcc);

            // Belt and braces: make sure the camera is on the new car.
            RCC_Camera rccCamera = scene.activePlayerCamera;
            if (rccCamera != null && rccCamera.gameObject.activeInHierarchy &&
                rccCamera.cameraTarget.playerVehicle != rcc)
            {
                rccCamera.SetTarget(rcc);
            }
        }

        private void BeginDriving()
        {
            if (vehicleReady) return; // guard against double-entry
            vehicleReady = true;
            ChangeState(drivingState);

            if (logStateChanges)
                Debug.Log("[PlayerStateManager] Initialized in Driving state");
        }

        private void Update() => currentState?.Update();
        private void FixedUpdate() => currentState?.FixedUpdate();

        public void ChangeState(PlayerState newState)
        {
            currentState?.Exit();

            string oldStateName = currentState?.GetType().Name ?? "None";
            string newStateName = newState?.GetType().Name ?? "None";

            currentState = newState;
            currentState?.Enter();

            if (logStateChanges)
                Debug.Log($"[PlayerStateManager] State changed: {oldStateName} → {newStateName}");

            // Tell listeners LAST - the new state is fully set up by now.
            OnStateChanged?.Invoke(currentState);
        }

        /// <summary>Get back into the current car.</summary>
        public void SwitchToDriving() => ChangeState(drivingState);

        /// <summary>
        /// NEW (swap): get into a specific car. If it isn't the current car, it
        /// becomes the current car first. The old car stays where it's parked
        /// (OnFootState already froze it and switched its engine off).
        /// </summary>
        public void SwitchToDriving(DrivableVehicle vehicle)
        {
            if (vehicle == null)
            {
                SwitchToDriving();
                return;
            }

            if (vehicle.gameObject != carGameObject)
                SetActiveVehicle(vehicle.gameObject);

            ChangeState(drivingState);   // unfreezes, control + engine on, RCC camera on
            RegisterWithRCC(carGameObject); // then point RCC (and its camera) at this car
        }

        public void SwitchToOnFoot()
        {
            // This scene may not have a walking controller set up yet -
            // fail safely rather than letting OnFootState crash on a null reference.
            if (playerCharacter == null)
            {
                Debug.LogWarning("[PlayerStateManager] Cannot switch to OnFoot - no playerCharacter assigned in this scene yet.");
                return;
            }
            ChangeState(onFootState);
        }

        /// <summary>
        /// NEW (river): go on foot at a given spot instead of beside the car
        /// (e.g. stepping off a river craft at the landing, out of the balloon, or off the skis).
        /// </summary>
        public void SwitchToOnFootAt(Vector3 position, Quaternion rotation)
        {
            onFootState.SetArrivalPoint(position, rotation);
            SwitchToOnFoot();
        }

        /// <summary>
        /// NEW (river): hop onto a river craft. Only allowed on foot - you can't
        /// drive onto a paddle board.
        /// </summary>
        public void SwitchToFloating(RiverCraftMover craft)
        {
            if (!IsOnFoot || craft == null || playerCharacter == null)
            {
                Debug.LogWarning("[PlayerStateManager] Cannot switch to Floating - must be on foot with a valid craft.");
                return;
            }
            floatingState.SetCraft(craft);
            ChangeState(floatingState);
        }

        /// <summary>
        /// NEW (balloon): climb into a hot air balloon. Only allowed on foot.
        /// </summary>
        public void SwitchToBallooning(BalloonMover balloon)
        {
            if (!IsOnFoot || balloon == null || playerCharacter == null)
            {
                Debug.LogWarning("[PlayerStateManager] Cannot switch to Ballooning - must be on foot with a valid balloon.");
                return;
            }
            ballooningState.SetBalloon(balloon);
            ChangeState(ballooningState);
        }

        /// <summary>
        /// NEW (ski): put on skis and start the run. Only allowed on foot.
        /// </summary>
        public void SwitchToSkiing(SkiRunMover skis)
        {
            if (!IsOnFoot || skis == null || !skis.IsReady || playerCharacter == null)
            {
                Debug.LogWarning("[PlayerStateManager] Cannot switch to Skiing - must be on foot with skis that are ready.");
                return;
            }
            skiingState.SetSkis(skis);
            ChangeState(skiingState);
        }

        /// <summary>
        /// NEW (lift): wait for a chair and ride up. Only allowed on foot.
        /// </summary>
        public void SwitchToChairlift(ChairliftBoardingPoint point)
        {
            if (!IsOnFoot || point == null || !point.CanBoard || playerCharacter == null)
            {
                Debug.LogWarning("[PlayerStateManager] Cannot ride the chairlift - must be on foot at a lift that's running.");
                return;
            }
            chairliftState.SetBoardingPoint(point);
            ChangeState(chairliftState);
        }

        /// <summary>
        /// NEW (fuel): lock or unlock getting into a car.
        /// OnFootState reads CarEntryLocked every frame, so the "Enter Car"
        /// prompt appears by itself as soon as this is unlocked.
        /// </summary>
        public void SetCarEntryLocked(bool locked)
        {
            if (CarEntryLocked == locked) return;
            CarEntryLocked = locked;

            if (logStateChanges)
                Debug.Log($"[PlayerStateManager] Car entry {(locked ? "LOCKED" : "unlocked")}");
        }

        private void OnDestroy()
        {
            RCC_SceneManager.OnVehicleChanged -= HandleRCCVehicleChanged;
        }

        private void OnGUI()
        {
            if (!showDebugInfo) return;
            GUI.Label(new Rect(10, 10, 300, 20), $"State: {currentState?.GetType().Name ?? "None"}");
            GUI.Label(new Rect(10, 30, 300, 20), $"Car: {(carGameObject != null ? carGameObject.name : "none")}");
        }
    }
}