// RCCVehicleAdapter.cs
// Location: Assets/Scripts/Player/RCCVehicleAdapter.cs
//
// UPDATED (Nov 2026 - fuel):
// - Also implements IFuelTank, so fuel code never touches RCC directly.
// - SetCanControl(false) now kills the engine, SetCanControl(true) starts it.
//   RCC's own SetCanControl only blocks input, so the engine kept idling
//   (and burning fuel) the whole time the player was on foot.
// Changes are marked "NEW (fuel)".
//
// UPDATED (20 Dec 2026 - car swap): changes marked "NEW (swap)".
// - SetCanControl also sets RCC's externalController (on when parked, off when
//   driving). Two reasons, both from reading RCC_CarControllerV4:
//     1. A car with canControl = true reads RCC_InputManager - so a parked
//        Pickup would steer and accelerate along with the car you're driving.
//     2. Every switched-on RCC car announces itself as "the player's car" one
//        frame after it's enabled, UNLESS externalController is set. A parked
//        car could otherwise steal the player from the muscle car at scene start.
// - Parked cars get the handbrake on (with externalController set, RCC no longer
//   applies it for us).
// - If the RCC controller is unticked on a car (as in RCC's demo Pickup prefab),
//   it is switched on with a warning - the car can't be driven without it.

using UnityEngine;

namespace RelaxingDrive.Player
{
    /// <summary>
    /// Adapts RCC's RCC_CarControllerV4 to the IVehicleController and IFuelTank interfaces.
    /// Attach to the same GameObject as the RCC car controller (Steam scenes).
    /// </summary>
    [RequireComponent(typeof(RCC_CarControllerV4))]
    public class RCCVehicleAdapter : MonoBehaviour, IVehicleController, IFuelTank
    {
        private RCC_CarControllerV4 rccController;

        private void Awake()
        {
            rccController = GetComponent<RCC_CarControllerV4>();

            // NEW (swap): an unticked controller means the car can never drive.
            if (!rccController.enabled)
            {
                rccController.enabled = true;
                Debug.LogWarning($"[RCCVehicleAdapter] '{name}': RCC_CarControllerV4 was unticked - switched it on. " +
                                 "Tick it on the prefab/scene object to silence this.", this);
            }
        }

        #region IVehicleController

        public void SetCanControl(bool canControl)
        {
            // NEW (swap): parked = "controlled externally" (by nobody), so RCC ignores
            // the player's inputs and never announces this car as the player's car.
            rccController.SetExternalControl(!canControl);
            rccController.SetCanControl(canControl);

            // NEW (swap): hold a parked car still. While driving, RCC overwrites
            // this from the player's input every frame, so this is safe.
            if (!canControl)
                rccController.handbrakeInput = 1f;

            // NEW (fuel): engine follows the player. Getting out (E / A, or a
            // fuel pump forcing the exit) switches it off so fuel only burns
            // while driving. Getting back in starts it again - StartEngine()
            // plays RCC's start clip and gives power after ~1 s, and does
            // nothing if the engine is already running.
            if (canControl)
                rccController.StartEngine();
            else
                rccController.KillEngine();
        }

        public float Speed => rccController.speed; // RCC already exposes km/h

        public Rigidbody Rigidbody => rccController.Rigid;

        public bool UsesOwnCamera => true;

        public void SetOwnCameraActive(bool active)
        {
            if (RCC_SceneManager.Instance != null && RCC_SceneManager.Instance.activePlayerCamera != null)
                RCC_SceneManager.Instance.activePlayerCamera.gameObject.SetActive(active);
        }

        #endregion

        #region IFuelTank - NEW (fuel)

        public bool UsesFuel => rccController.useFuelConsumption;

        public float FuelCapacity => rccController.fuelTankCapacity;

        public float FuelLitres => rccController.fuelTank;

        public float FuelPercent => FuelCapacity > 0f ? (FuelLitres / FuelCapacity) * 100f : 100f;

        public void AddFuel(float litres)
        {
            // RCC's Fuel() only ever subtracts, so topping up is just writing the field.
            // If the tank had run dry, RCC set fuelInput = 0 - that's restored when the
            // player gets back in, because SetCanControl(true) -> StartEngine() sets
            // fuelInput = 1.
            rccController.fuelTank = Mathf.Clamp(rccController.fuelTank + litres, 0f, rccController.fuelTankCapacity);
        }

        #endregion
    }
}