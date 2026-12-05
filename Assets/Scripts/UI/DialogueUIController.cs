// DialogueUIController.cs
// Location: Assets/Scripts/UI/DialogueUIController.cs  (replaces the old DialogueUIController.cs)
//
// Draws the dialogue box (UI Toolkit). It only LISTENS to DialogueManager's
// events and updates labels - it never decides what is said or when
// (Single Responsibility + Observer pattern).
//
// SELF-SETUP (Dec 2026 fix): the UI wasn't showing because the UIDocument had
// nothing to draw. This script now sets up its own UIDocument:
//   1. UXML  - uses the 'layout' slot; if empty, puts Dialogue.uxml on the UIDocument.
//   2. USS   - uses the 'styleSheet' slot; adds Dialogue.uss to the root.
//   3. Panel Settings - if the UIDocument has none, borrows the HUD's
//      (any other UIDocument in the scene). Without Panel Settings nothing renders.
//   4. Sort Order - puts the box above the HUD.
//
// How the files are found:
//   In the EDITOR, Reset()/OnValidate() search the project for "Dialogue" UXML/USS
//   assets (AssetDatabase) and fill the slots automatically. Because they are
//   saved into the slots, BUILDS work too - AssetDatabase doesn't exist in a
//   build, so a build can only use what was saved in the Inspector.
//   Every auto-fill logs a warning naming the slot (project rule: never fail silently).
//
// Setup: empty GameObject "DialogueUI" + this component. That's it - the
// UIDocument is added automatically (RequireComponent).

using UnityEngine;
using UnityEngine.UIElements;
using RelaxingDrive.Core;
using RelaxingDrive.Data;
using RelaxingDrive.Player;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace RelaxingDrive.UI
{
    [RequireComponent(typeof(UIDocument))]
    public class DialogueUIController : MonoBehaviour
    {
        // Must match Dialogue.uxml / Dialogue.uss
        private const string BoxName = "dialogue-box";
        private const string SpeakerName = "dialogue-speaker";
        private const string TextName = "dialogue-text";
        private const string ContinueName = "dialogue-continue";
        private const string VisibleClass = "dialogue-box--visible";
        private const string PlayerClass = "dialogue-box--player";

        // File names searched for in the editor
        private const string LayoutAssetName = "Dialogue";
        private const string StyleAssetName = "Dialogue";

        [Header("UI Files (auto-filled in the editor if empty)")]
        [Tooltip("Dialogue.uxml")]
        [SerializeField] private VisualTreeAsset layout;
        [Tooltip("Dialogue.uss")]
        [SerializeField] private StyleSheet styleSheet;
        [Tooltip("Drawn above UIDocuments with a lower number (the HUD is usually 0).")]
        [SerializeField] private float sortOrder = 50f;

        [Header("References (auto-found if left empty)")]
        [SerializeField] private UIDocument uiDocument;
        [SerializeField] private DialogueManager dialogueManager;
        [SerializeField] private PlayerInputReader inputReader;

        [Header("Continue Hint")]
        [SerializeField] private string nextText = "Next";
        [SerializeField] private string doneText = "Done";
        [Tooltip("Shown if there's no PlayerInputReader to ask.")]
        [SerializeField] private string fallbackKeyLabel = "E";

        [Header("Debug")]
        [SerializeField] private bool showDebugLogs = true;

        private VisualElement box;
        private Label speakerLabel;
        private Label textLabel;
        private Label continueLabel;
        private bool isLastLine;

        #region Unity Lifecycle

        private void Awake()
        {
            uiDocument = Resolve(uiDocument, nameof(uiDocument));
            dialogueManager = Resolve(dialogueManager, nameof(dialogueManager));
            inputReader = Resolve(inputReader, nameof(inputReader));

            SetUpDocument();
        }

        private void OnEnable()
        {
            QueryElements();

            if (dialogueManager != null)
            {
                dialogueManager.OnDialogueLineChanged += HandleLineChanged;
                dialogueManager.OnDialogueEnded += HandleDialogueEnded;
            }

            if (inputReader != null)
            {
                inputReader.OnDeviceChanged += HandleDeviceChanged;
            }
        }

        private void OnDisable()
        {
            // Mirror OnEnable exactly.
            if (dialogueManager != null)
            {
                dialogueManager.OnDialogueLineChanged -= HandleLineChanged;
                dialogueManager.OnDialogueEnded -= HandleDialogueEnded;
            }

            if (inputReader != null)
            {
                inputReader.OnDeviceChanged -= HandleDeviceChanged;
            }
        }

        #endregion

        #region Document Setup

        /// <summary>
        /// Gives the UIDocument everything it needs to draw: Panel Settings,
        /// sort order, the UXML layout and the USS styles.
        /// </summary>
        private void SetUpDocument()
        {
            if (uiDocument == null) return;

            // 1. Panel Settings - without these a UIDocument draws nothing at all.
            if (uiDocument.panelSettings == null)
            {
                PanelSettings borrowed = FindOtherPanelSettings();
                if (borrowed != null)
                {
                    uiDocument.panelSettings = borrowed;
                    Debug.LogWarning($"[DialogueUIController] UIDocument had no Panel Settings - " +
                                     $"borrowed '{borrowed.name}' from another UIDocument. Assign it to stop this warning.", this);
                }
                else
                {
                    Debug.LogWarning("[DialogueUIController] UIDocument has no Panel Settings and none were found " +
                                     "in the scene - the dialogue box can't be drawn!", this);
                }
            }

            // 2. Draw above the HUD.
            uiDocument.sortingOrder = sortOrder;

            // 3. Layout (UXML). Setting visualTreeAsset rebuilds the document's tree.
            if (layout == null)
            {
                Debug.LogWarning("[DialogueUIController] 'layout' slot is empty - assign Dialogue.uxml.", this);
            }
            else if (uiDocument.visualTreeAsset != layout)
            {
                uiDocument.visualTreeAsset = layout;
                Log($"Layout set to '{layout.name}'");
            }

            // 4. Styles (USS) - added in code, so the UXML needs no file path inside it.
            if (styleSheet == null)
            {
                Debug.LogWarning("[DialogueUIController] 'styleSheet' slot is empty - assign Dialogue.uss.", this);
            }
            else
            {
                VisualElement root = uiDocument.rootVisualElement;
                if (root != null && !root.styleSheets.Contains(styleSheet))
                {
                    root.styleSheets.Add(styleSheet);
                    Log($"Style sheet '{styleSheet.name}' added");
                }
            }
        }

        /// <summary>Panel Settings from any other UIDocument in the scene (usually the HUD).</summary>
        private PanelSettings FindOtherPanelSettings()
        {
            foreach (UIDocument doc in FindObjectsByType<UIDocument>(FindObjectsSortMode.None))
            {
                if (doc != uiDocument && doc.panelSettings != null) return doc.panelSettings;
            }
            return null;
        }

        #endregion

        #region Event Handlers

        private void HandleLineChanged(DialogueLine line, int index, int count)
        {
            if (!EnsureElements()) return;

            speakerLabel.text = line.SpeakerName;
            textLabel.text = line.Text;

            // Player lines get their own look (see .dialogue-box--player in the USS).
            box.EnableInClassList(PlayerClass, line.IsPlayerLine);

            isLastLine = index >= count - 1;
            RefreshContinueLabel();

            box.AddToClassList(VisibleClass); // USS transition fades it in
            Log($"Showing line {index + 1}/{count}");
        }

        private void HandleDialogueEnded(DialogueData ended)
        {
            if (!EnsureElements()) return;
            box.RemoveFromClassList(VisibleClass); // fades out
            Log("Hidden");
        }

        private void HandleDeviceChanged(InputDeviceType device)
        {
            // Swap "E" ↔ "A" mid-conversation if the player picks up the pad.
            if (box != null && box.ClassListContains(VisibleClass)) RefreshContinueLabel();
        }

        #endregion

        #region Helpers

        private void RefreshContinueLabel()
        {
            if (continueLabel == null) return;
            string key = inputReader != null ? inputReader.InteractLabel : fallbackKeyLabel;
            continueLabel.text = $"{key}  {(isLastLine ? doneText : nextText)}";
        }

        private void QueryElements()
        {
            if (uiDocument == null || uiDocument.rootVisualElement == null) return;

            VisualElement root = uiDocument.rootVisualElement;
            box = root.Q<VisualElement>(BoxName);
            speakerLabel = root.Q<Label>(SpeakerName);
            textLabel = root.Q<Label>(TextName);
            continueLabel = root.Q<Label>(ContinueName);
        }

        /// <summary>
        /// UIDocument can rebuild its tree (e.g. when re-enabled), which drops our
        /// elements and the added style sheet - so set up and query again if needed.
        /// </summary>
        private bool EnsureElements()
        {
            if (box == null || box.panel == null || speakerLabel == null || textLabel == null || continueLabel == null)
            {
                SetUpDocument();
                QueryElements();
            }

            bool ok = box != null && speakerLabel != null && textLabel != null && continueLabel != null;
            if (!ok)
            {
                Debug.LogWarning("[DialogueUIController] Dialogue elements not found - check the 'layout' slot " +
                                 "holds Dialogue.uxml (names: dialogue-box, dialogue-speaker, dialogue-text, dialogue-continue).", this);
            }
            return ok;
        }

        /// <summary>
        /// Project rule: an empty Inspector slot falls back to the same GameObject,
        /// then the scene, and always says so. Broken references never fail silently.
        /// </summary>
        private T Resolve<T>(T current, string slotName) where T : Component
        {
            if (current != null) return current;

            T found = GetComponent<T>();
            if (found == null) found = FindFirstObjectByType<T>();

            Debug.LogWarning($"[DialogueUIController] '{slotName}' slot is empty - " +
                             (found != null ? $"auto-found on '{found.gameObject.name}'." : "none found in the scene!"), this);
            return found;
        }

        private void Log(string message)
        {
            if (showDebugLogs) Debug.Log($"[DialogueUIController] {message}", this);
        }

        #endregion

        #region Editor Auto-Fill

#if UNITY_EDITOR
        // Reset runs when the component is first added (or Reset from the ⋮ menu);
        // OnValidate runs whenever the Inspector changes. Both fill empty slots
        // from the project, and the values are SAVED, so builds get them too.
        private void Reset() => AutoFillAssets();
        private void OnValidate() => AutoFillAssets();

        private void AutoFillAssets()
        {
            if (layout == null)
            {
                layout = FindAsset<VisualTreeAsset>(LayoutAssetName);
                if (layout != null)
                    Debug.LogWarning($"[DialogueUIController] 'layout' slot was empty - auto-filled with " +
                                     $"'{AssetDatabase.GetAssetPath(layout)}'.", this);
            }

            if (styleSheet == null)
            {
                styleSheet = FindAsset<StyleSheet>(StyleAssetName);
                if (styleSheet != null)
                    Debug.LogWarning($"[DialogueUIController] 'styleSheet' slot was empty - auto-filled with " +
                                     $"'{AssetDatabase.GetAssetPath(styleSheet)}'.", this);
            }
        }

        /// <summary>Finds an asset of type T whose file name is exactly 'assetName'.</summary>
        private static T FindAsset<T>(string assetName) where T : Object
        {
            foreach (string guid in AssetDatabase.FindAssets($"{assetName} t:{typeof(T).Name}"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (System.IO.Path.GetFileNameWithoutExtension(path) == assetName)
                    return AssetDatabase.LoadAssetAtPath<T>(path);
            }
            return null;
        }
#endif

        #endregion
    }
}