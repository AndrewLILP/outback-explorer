// DayCycleDebugKeys.cs
// Location: Assets/Scripts/World/DayCycle/DayCycleDebugKeys.cs
//
// Dev-only shortcuts for testing the day cycle (same chord style as SteamCaptureTool):
//
//   Skip ahead   : hold ` + T   |  Gamepad: hold View/Select + RB
//                  Jumps to 25 s before the current period ends.
//                  In Dusk that shows "A new day is dawning", then Day 2.
//   Time speed   : hold ` + Y   |  Gamepad: hold View/Select + LB
//                  Cycles x1 -> x10 -> x60 -> x1 (x60 = a 5-min period in 5 s).
//
// Removes itself from release builds (Debug.isDebugBuild is false there), so
// it's safe to leave in the scene. Actions are built in code so the main
// .inputactions asset isn't touched by dev tooling.
//
// Setup: add to the DayCycle GameObject (or the DevTools object).

using UnityEngine;
using UnityEngine.InputSystem;

namespace RelaxingDrive.World
{
    public class DayCycleDebugKeys : MonoBehaviour
    {
        [Tooltip("Found automatically if left empty.")]
        [SerializeField] private TimeOfDayManager timeOfDay;

        [Tooltip("Skip ahead lands this many seconds before the period ends. " +
                 "Keep it above Day Cycle Data's New Day Warning Seconds so the warning is seen.")]
        [Min(1f)]
        [SerializeField] private float skipLeadSeconds = 25f;

        [SerializeField] private float[] speedSteps = { 1f, 10f, 60f };

        private InputAction skipAction;
        private InputAction speedAction;
        private int speedStepIndex;

        private void Awake()
        {
            if (!Debug.isDebugBuild)
            {
                Destroy(this);
                return;
            }

            skipAction = new InputAction("DevDaySkip", InputActionType.Button);
            skipAction.AddCompositeBinding("OneModifier")
                .With("Modifier", "<Keyboard>/backquote")
                .With("Binding", "<Keyboard>/t");
            skipAction.AddCompositeBinding("OneModifier")
                .With("Modifier", "<Gamepad>/select")
                .With("Binding", "<Gamepad>/rightShoulder");

            speedAction = new InputAction("DevDaySpeed", InputActionType.Button);
            speedAction.AddCompositeBinding("OneModifier")
                .With("Modifier", "<Keyboard>/backquote")
                .With("Binding", "<Keyboard>/y");
            speedAction.AddCompositeBinding("OneModifier")
                .With("Modifier", "<Gamepad>/select")
                .With("Binding", "<Gamepad>/leftShoulder");
        }

        private void Start()
        {
            if (timeOfDay != null) return;

            timeOfDay = GetComponent<TimeOfDayManager>();
            if (timeOfDay == null) timeOfDay = FindFirstObjectByType<TimeOfDayManager>();

            if (timeOfDay != null)
                Debug.LogWarning($"[DayCycleDebugKeys] Time Of Day slot was empty - auto-found it on '{timeOfDay.name}'.", this);
            else
                Debug.LogWarning("[DayCycleDebugKeys] No TimeOfDayManager in the scene - debug keys do nothing.", this);
        }

        private void OnEnable()
        {
            if (skipAction == null) return; // Awake bailed out (release build)

            skipAction.performed += OnSkip;
            speedAction.performed += OnSpeed;
            skipAction.Enable();
            speedAction.Enable();
        }

        private void OnDisable()
        {
            if (skipAction == null) return;

            skipAction.performed -= OnSkip;
            speedAction.performed -= OnSpeed;
            skipAction.Disable();
            speedAction.Disable();
        }

        private void OnDestroy()
        {
            skipAction?.Dispose();
            speedAction?.Dispose();
        }

        private void OnSkip(InputAction.CallbackContext _)
        {
            if (timeOfDay != null) timeOfDay.JumpToNearEndOfPeriod(skipLeadSeconds);
        }

        private void OnSpeed(InputAction.CallbackContext _)
        {
            if (timeOfDay == null || speedSteps == null || speedSteps.Length == 0) return;

            speedStepIndex = (speedStepIndex + 1) % speedSteps.Length;
            timeOfDay.TimeMultiplier = speedSteps[speedStepIndex];
            Debug.Log($"[DayCycleDebugKeys] Day speed x{timeOfDay.TimeMultiplier}");
        }
    }
}