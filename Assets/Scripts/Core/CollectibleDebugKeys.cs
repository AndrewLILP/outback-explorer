// CollectibleDebugKeys.cs
// Location: Assets/Scripts/Core/CollectibleDebugKeys.cs
//
// Dev-only shortcuts for testing collectibles before any shop or pickup exists
// (same chord style as DayCycleDebugKeys / SteamCaptureTool):
//
//   Collect from test source : hold ` + K  |  Gamepad: hold View/Select + X
//       Behaves like a real shop: works once per day. Press it twice -> the
//       second press is refused. Skip to the next day (` + T in Dusk) -> works again.
//   Add one directly         : hold ` + L   (ignores source rules)
//   Print collection         : hold ` + J   (counts + which sources were used on which day)
//
// Removes itself from release builds (Debug.isDebugBuild is false there).
// Actions are built in code so the main .inputactions asset isn't touched.
//
// Setup: add to the DayCycle GameObject (or a DevTools object) and drag a
// CollectibleData into "Test Item". If empty, the first catalog item is used.

using UnityEngine;
using UnityEngine.InputSystem;
using RelaxingDrive.Data;

namespace RelaxingDrive.Core
{
    public class CollectibleDebugKeys : MonoBehaviour
    {
        [Tooltip("Item the debug keys add. If empty: the first item in the CollectibleCatalog.")]
        [SerializeField] private CollectibleData testItem;

        [Tooltip("Pretend source id for ` + K. Shows up in the save file like a real shop would.")]
        [SerializeField] private string testSourceId = "debug_test_source";

        [SerializeField] private CollectibleRefresh testRefresh = CollectibleRefresh.OncePerDay;

        private InputAction collectAction;
        private InputAction addAction;
        private InputAction printAction;

        private void Awake()
        {
            if (!Debug.isDebugBuild)
            {
                Destroy(this);
                return;
            }

            collectAction = MakeChord("DevCollectFromSource", "<Keyboard>/k");
            collectAction.AddCompositeBinding("OneModifier")
                .With("Modifier", "<Gamepad>/select")
                .With("Binding", "<Gamepad>/buttonWest");

            addAction = MakeChord("DevCollectAdd", "<Keyboard>/l");
            printAction = MakeChord("DevCollectPrint", "<Keyboard>/j");
        }

        // Backtick + key, built in code.
        private static InputAction MakeChord(string actionName, string keyPath)
        {
            var action = new InputAction(actionName, InputActionType.Button);
            action.AddCompositeBinding("OneModifier")
                .With("Modifier", "<Keyboard>/backquote")
                .With("Binding", keyPath);
            return action;
        }

        private void Start()
        {
            if (testItem != null) return;

            // Fallback: first item in the catalog, with a warning naming the slot.
            CollectibleCatalog catalog = CollectibleManager.Instance != null ? CollectibleManager.Instance.Catalog : null;
            if (catalog != null && catalog.Count > 0)
                testItem = catalog.Items[0];

            if (testItem != null)
                Debug.LogWarning($"[CollectibleDebugKeys] Test Item slot was empty - using '{testItem.name}' from the catalog.", this);
            else
                Debug.LogWarning("[CollectibleDebugKeys] Test Item slot is empty and the catalog has no items - ` + K / ` + L do nothing.", this);
        }

        private void OnEnable()
        {
            if (collectAction == null) return; // Awake bailed out (release build)

            collectAction.performed += OnCollect;
            addAction.performed += OnAdd;
            printAction.performed += OnPrint;
            collectAction.Enable();
            addAction.Enable();
            printAction.Enable();
        }

        private void OnDisable()
        {
            if (collectAction == null) return;

            collectAction.performed -= OnCollect;
            addAction.performed -= OnAdd;
            printAction.performed -= OnPrint;
            collectAction.Disable();
            addAction.Disable();
            printAction.Disable();
        }

        private void OnDestroy()
        {
            collectAction?.Dispose();
            addAction?.Dispose();
            printAction?.Dispose();
        }

        private void OnCollect(InputAction.CallbackContext _)
        {
            if (testItem == null || CollectibleManager.Instance == null) return;

            bool added = CollectibleManager.Instance.TryCollectFromSource(testSourceId, testRefresh, testItem);
            if (!added)
                Debug.Log($"[CollectibleDebugKeys] '{testSourceId}' refused - {(testRefresh == CollectibleRefresh.OncePerDay ? "come back tomorrow" : "already claimed")}.");
        }

        private void OnAdd(InputAction.CallbackContext _)
        {
            if (testItem != null && CollectibleManager.Instance != null)
                CollectibleManager.Instance.Add(testItem);
        }

        private void OnPrint(InputAction.CallbackContext _)
        {
            if (CollectibleManager.Instance != null)
                CollectibleManager.Instance.PrintCollection();
        }
    }
}