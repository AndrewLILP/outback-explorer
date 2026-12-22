// ResumeSpawnController.cs
// Location: Assets/Scripts/Player/ResumeSpawnController.cs
//
// Lives in the GAMEPLAY scene. Two jobs, both RCC-specific (like
// SpeedLimitRespawner):
//   1. Capture()  - called by PauseFlowManager just before the pause scene
//                   loads. Records the car's position + speed limit state.
//   2. Start()    - when the gameplay scene loads again, if the player chose
//                   "Where I left off", moves the car back with RCC.Transport.
//
// If the player chose "Return to start position" (or this is a fresh launch /
// new game), it does nothing and RCC_Spawner's normal spawn is used
// (the starting muscle car, at the start).
//
// UPDATED (20 Dec 2026, car swap): changes marked "NEW (swap)".
//   - Remembers WHICH car the player was in. Pausing reloads the scene, and
//     RCC_Spawner always spawns the starting muscle car, so before this every
//     resume put you back in the muscle car.
//   - Capture(): if the player is in another car (e.g. "Pickup"), stores its
//     scene object name and where the muscle car was parked.
//   - Start(): after the muscle car spawns, finds that car by name, puts the
//     player in it (PlayerStateManager.SwitchToDriving), moves it to where you
//     paused, and parks the muscle car back where you left it.
//   - Other parked cars (e.g. the Jeep) go back to their scene spots - saving
//     every car's position belongs to the save system.
//   - Car names must be unique in the scene (Pickup, Jeep...) - a warning is
//     logged if two share a name.
//
// Setup: add to any GameObject in the gameplay scene (e.g. the same object as
// SpeedLimitMonitor), then drag it into PauseFlowManager's "Resume Spawn" slot.

using System.Collections;
using UnityEngine;
using RelaxingDrive.Core;
using RelaxingDrive.World; // NEW (swap): DrivableVehicle

namespace RelaxingDrive.Player
{
    public class ResumeSpawnController : MonoBehaviour
    {
        [Header("References")]
        [Tooltip("Leave empty to find it automatically.")]
        [SerializeField] private SpeedLimitMonitor speedLimitMonitor;

        [Header("Restore")]
        [Tooltip("Lift the car slightly so its wheels don't start inside the road.")]
        [SerializeField] private float liftOnRestore = 0.3f;

        [Tooltip("RCC spawns the car at runtime - wait up to this long for it.")]
        [SerializeField] private float maxWaitForCarSeconds = 5f;

        [Tooltip("NEW (swap): seconds the parked muscle car gets to drop onto its wheels before it's frozen.")]
        [SerializeField, Min(0f)] private float parkSettleSeconds = 1f;

        [Header("Debug")]
        [SerializeField] private bool showDebugLogs = true;

        // NEW (swap): the car RCC_Spawner created this load (the muscle car).
        private RCC_CarControllerV4 startingCar;

        private void Awake()
        {
            if (speedLimitMonitor == null)
            {
                speedLimitMonitor = FindFirstObjectByType<SpeedLimitMonitor>();
                if (speedLimitMonitor != null)
                    Debug.LogWarning($"[ResumeSpawnController] 'speedLimitMonitor' slot was empty - using '{speedLimitMonitor.name}'.", this);
                else
                    Debug.LogWarning("[ResumeSpawnController] 'speedLimitMonitor' slot is empty and none found - speed limit state won't be restored.", this);
            }
        }

        /// <summary>Snapshot the car before the gameplay scene unloads.</summary>
        public void Capture()
        {
            RCC_CarControllerV4 car = GetCar();

            if (car == null)
            {
                // Nothing to restore - the menu will just offer a normal resume.
                ResumeSpawnHandoff.Clear();
                Log("No active car to capture - resume will use the start position.");
                return;
            }

            bool limitOn = speedLimitMonitor == null || speedLimitMonitor.LimitEnabled;
            float limitKmh = speedLimitMonitor != null ? speedLimitMonitor.SpeedLimitKmh : 65f;

            ResumeSpawnHandoff.Capture(car.transform.position, car.transform.rotation, limitOn, limitKmh);

            // NEW (swap): in a different car than the one RCC spawned? Remember which,
            // and where the starting car is parked.
            if (startingCar != null && car != startingCar)
            {
                ResumeSpawnHandoff.CaptureVehicle(car.name,
                                                  startingCar.transform.position,
                                                  startingCar.transform.rotation);
                Log($"Captured '{car.name}' at {car.transform.position} (starting car parked at {startingCar.transform.position})");
            }
            else
            {
                Log($"Captured car at {car.transform.position} (limit {(limitOn ? "on" : "off")})");
            }
        }

        // Start can be a coroutine: Unity runs it over several frames for us.
        private IEnumerator Start()
        {
            bool restore = ResumeSpawnHandoff.ShouldRestore;

            // Copy the values, then clear straight away so a later reload
            // (New Game, hold-1) can never reuse an old position.
            Vector3 position = ResumeSpawnHandoff.Position + Vector3.up * liftOnRestore;
            Quaternion rotation = ResumeSpawnHandoff.Rotation;
            bool limitOn = ResumeSpawnHandoff.SpeedLimitEnabled;
            float limitKmh = ResumeSpawnHandoff.SpeedLimitKmh;
            string vehicleName = ResumeSpawnHandoff.VehicleName;                // NEW (swap)
            bool hasStartingPose = ResumeSpawnHandoff.HasStartingCarPose;       // NEW (swap)
            Vector3 startingPos = ResumeSpawnHandoff.StartingCarPosition + Vector3.up * liftOnRestore;
            Quaternion startingRot = ResumeSpawnHandoff.StartingCarRotation;
            ResumeSpawnHandoff.Clear();

            // Wait for RCC to spawn the player car.
            // NEW (swap): ALWAYS wait now, even with nothing to restore - Capture()
            // needs to know which car was the starting one.
            float waited = 0f;
            RCC_CarControllerV4 car = GetCar();
            while (car == null && waited < maxWaitForCarSeconds)
            {
                yield return null;
                waited += Time.unscaledDeltaTime;
                car = GetCar();
            }

            if (car == null)
            {
                if (restore) Debug.LogWarning("[ResumeSpawnController] Car never spawned - staying at the start position.");
                yield break;
            }

            startingCar = car; // NEW (swap)

            if (!restore) yield break;

            // NEW (swap): the player was in a different car - put them back in it.
            RCC_CarControllerV4 target = car;
            if (!string.IsNullOrEmpty(vehicleName))
            {
                DrivableVehicle vehicle = FindVehicleByName(vehicleName);
                RCC_CarControllerV4 vehicleRcc = vehicle != null ? vehicle.GetComponent<RCC_CarControllerV4>() : null;

                if (vehicleRcc == null)
                {
                    Debug.LogWarning($"[ResumeSpawnController] Couldn't find drivable car '{vehicleName}' - resuming in the starting car.", this);
                }
                else
                {
                    // PlayerStateManager picks up the spawned car at the end of its
                    // first frame. Wait until it's driving it, so the swap is clean.
                    PlayerStateManager psm = PlayerStateManager.Instance;
                    waited = 0f;
                    while ((psm == null || !psm.IsDriving || psm.CarGameObject != car.gameObject) &&
                           waited < maxWaitForCarSeconds)
                    {
                        yield return null;
                        waited += Time.unscaledDeltaTime;
                        psm = PlayerStateManager.Instance;
                    }

                    if (psm == null || !psm.IsDriving)
                    {
                        Debug.LogWarning("[ResumeSpawnController] Player never started driving - resuming in the starting car.", this);
                    }
                    else
                    {
                        // Same path as walking up and pressing E: the starting car's
                        // control and engine go off, the new car is unfrozen, RCC and
                        // its camera switch to it.
                        psm.SwitchToDriving(vehicle);
                        target = vehicleRcc;

                        // The starting car goes back to where it was parked, then freezes.
                        if (hasStartingPose) RCC.Transport(car, startingPos, startingRot);
                        StartCoroutine(FreezeWhenSettled(car));

                        Log($"Back in '{vehicle.name}'");
                    }
                }
            }

            RCC.Transport(target, position, rotation);
            Log($"Restored '{target.name}' to {position}");

            // Let physics run one step first: if the start spawn sits inside a
            // SpeedLimitGate trigger, that gate fires now and we overwrite it after.
            yield return new WaitForFixedUpdate();

            if (speedLimitMonitor != null)
            {
                speedLimitMonitor.SpeedLimitKmh = limitKmh;
                speedLimitMonitor.LimitEnabled = limitOn;
            }
        }

        /// <summary>
        /// NEW (swap): parked cars are frozen (kinematic) once they're resting on
        /// their wheels - same as DrivableVehicle does at scene start. Skipped if
        /// the player has got back into it in the meantime.
        /// </summary>
        private IEnumerator FreezeWhenSettled(RCC_CarControllerV4 parked)
        {
            if (parkSettleSeconds > 0f) yield return new WaitForSeconds(parkSettleSeconds);

            if (parked == null || parked.Rigid == null) yield break;

            PlayerStateManager psm = PlayerStateManager.Instance;
            if (psm != null && psm.CarGameObject == parked.gameObject) yield break;

            parked.Rigid.linearVelocity = Vector3.zero;
            parked.Rigid.angularVelocity = Vector3.zero;
            parked.Rigid.isKinematic = true;
            Log($"Parked '{parked.name}' frozen");
        }

        /// <summary>NEW (swap): find a drivable car by its scene object name.</summary>
        private DrivableVehicle FindVehicleByName(string vehicleName)
        {
            DrivableVehicle found = null;
            foreach (DrivableVehicle v in FindObjectsByType<DrivableVehicle>(FindObjectsSortMode.None))
            {
                if (v.name != vehicleName) continue;

                if (found != null)
                {
                    Debug.LogWarning($"[ResumeSpawnController] Two cars are named '{vehicleName}' - rename one so resume picks the right car.", this);
                    break;
                }
                found = v;
            }
            return found;
        }

        private static RCC_CarControllerV4 GetCar()
        {
            return RCC_SceneManager.Instance != null
                ? RCC_SceneManager.Instance.activePlayerVehicle
                : null;
        }

        private void Log(string message)
        {
            if (showDebugLogs) Debug.Log($"[ResumeSpawnController] {message}");
        }
    }
}