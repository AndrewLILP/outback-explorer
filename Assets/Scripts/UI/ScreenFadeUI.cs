// ScreenFadeUI.cs
// Location: Assets/Scripts/UI/ScreenFadeUI.cs
//
// A full-screen fade (to black by default) with an optional centred message.
// Used by WaterRespawner; reusable for anything else that needs a gentle
// cut (sleeping to the next day, scene changes, the photo mode later).
//
// No UXML/USS files this time: the whole UI is two elements, so it's built
// in code. That keeps setup to "add the component", and the look is tweaked
// from the Inspector (colours, font size).
//
// SELF-SETUP (same idea as CollectibleToastUI): own UIDocument, borrows the
// HUD's Panel Settings if it has none, and warns about every empty slot.
//
// Setup: add this component (a UIDocument is added with it). Put it on the
// WaterRespawn GameObject or its own "ScreenFadeUI" object.

using System.Collections;
using UnityEngine;
using UnityEngine.UIElements;

namespace RelaxingDrive.UI
{
    [RequireComponent(typeof(UIDocument))]
    public class ScreenFadeUI : MonoBehaviour
    {
        [Header("References (auto-found if left empty)")]
        [SerializeField] private UIDocument uiDocument;

        [Header("Look")]
        [SerializeField] private Color fadeColour = Color.black;
        [Tooltip("Same warm cream as the HUD text.")]
        [SerializeField] private Color textColour = new Color(238f / 255f, 230f / 255f, 214f / 255f);
        [Tooltip("Message size in px. 28 reads comfortably at 1280x800 on the Deck.")]
        [SerializeField, Min(12)] private int fontSize = 28;

        [Tooltip("Above HUD (0), toast (40) and dialogue (50) - the fade covers everything.")]
        [SerializeField] private float sortOrder = 90f;

        private VisualElement overlay;
        private Label messageLabel;
        private float currentAlpha;

        /// <summary>True when the screen is fully or partly covered.</summary>
        public bool IsCovering => currentAlpha > 0.001f;

        private void Awake()
        {
            if (uiDocument == null)
            {
                uiDocument = GetComponent<UIDocument>(); // RequireComponent guarantees one
                Debug.LogWarning("[ScreenFadeUI] 'uiDocument' slot was empty - using the one on this GameObject.", this);
            }

            SetUpDocument();
        }

        /// <summary>Text shown in the middle of the fade. Empty = no text.</summary>
        public void SetMessage(string text)
        {
            if (!EnsureElements()) return;
            bool hasText = !string.IsNullOrEmpty(text);
            messageLabel.text = hasText ? text : "";
            messageLabel.style.display = hasText ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <summary>
        /// Fade to the given cover amount (1 = fully covered, 0 = clear) over 'seconds'.
        /// Use with yield return from a coroutine. Scaled time, so pausing freezes it.
        /// </summary>
        public IEnumerator FadeTo(float targetAlpha, float seconds)
        {
            if (!EnsureElements()) yield break;

            float start = currentAlpha;
            float elapsed = 0f;

            while (elapsed < seconds)
            {
                elapsed += Time.deltaTime;
                // SmoothStep eases in and out - feels softer than a straight line.
                float t = Mathf.SmoothStep(0f, 1f, elapsed / seconds);
                SetAlpha(Mathf.Lerp(start, targetAlpha, t));
                yield return null;
            }

            SetAlpha(targetAlpha);
        }

        /// <summary>Clear the screen straight away (safety net if a sequence is interrupted).</summary>
        public void HideImmediately()
        {
            if (!EnsureElements()) return;
            SetAlpha(0f);
            SetMessage("");
        }

        private void SetAlpha(float alpha)
        {
            currentAlpha = Mathf.Clamp01(alpha);
            overlay.style.opacity = currentAlpha;
            // Fully clear -> take it out of the layout so it costs nothing to draw.
            overlay.style.display = IsCovering ? DisplayStyle.Flex : DisplayStyle.None;
        }

        #region Document Setup

        private void SetUpDocument()
        {
            if (uiDocument == null) return;

            // Panel Settings - without these a UIDocument draws nothing.
            if (uiDocument.panelSettings == null)
            {
                PanelSettings borrowed = FindOtherPanelSettings();
                if (borrowed != null)
                {
                    uiDocument.panelSettings = borrowed;
                    Debug.LogWarning($"[ScreenFadeUI] UIDocument had no Panel Settings - borrowed '{borrowed.name}'. " +
                                     "Assign it to stop this warning.", this);
                }
                else
                {
                    Debug.LogWarning("[ScreenFadeUI] UIDocument has no Panel Settings and none were found - " +
                                     "the fade can't be drawn!", this);
                }
            }

            uiDocument.sortingOrder = sortOrder;
        }

        private PanelSettings FindOtherPanelSettings()
        {
            foreach (UIDocument doc in FindObjectsByType<UIDocument>(FindObjectsSortMode.None))
            {
                if (doc != uiDocument && doc.panelSettings != null) return doc.panelSettings;
            }
            return null;
        }

        /// <summary>
        /// Builds the overlay on first use, and again if the UIDocument rebuilt its
        /// tree (which throws our elements away - the same problem the toast had).
        /// </summary>
        private bool EnsureElements()
        {
            if (overlay != null && overlay.panel != null) return true;

            VisualElement root = uiDocument != null ? uiDocument.rootVisualElement : null;
            if (root == null)
            {
                Debug.LogWarning("[ScreenFadeUI] No root visual element - check the UIDocument has Panel Settings.", this);
                return false;
            }

            // Never block clicks/navigation meant for other UI.
            root.pickingMode = PickingMode.Ignore;

            overlay = new VisualElement { name = "screen-fade", pickingMode = PickingMode.Ignore };
            overlay.style.position = Position.Absolute;
            overlay.style.left = 0;
            overlay.style.top = 0;
            overlay.style.right = 0;
            overlay.style.bottom = 0;
            overlay.style.backgroundColor = fadeColour;
            overlay.style.justifyContent = Justify.Center;
            overlay.style.alignItems = Align.Center;

            messageLabel = new Label { name = "screen-fade-message", pickingMode = PickingMode.Ignore };
            messageLabel.style.fontSize = fontSize;
            messageLabel.style.color = textColour;
            messageLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
            messageLabel.style.whiteSpace = WhiteSpace.Normal; // long messages wrap instead of running off-screen
            messageLabel.style.maxWidth = Length.Percent(70);
            messageLabel.style.display = DisplayStyle.None;

            overlay.Add(messageLabel);
            root.Add(overlay);

            SetAlpha(currentAlpha);
            return true;
        }

        #endregion
    }
}