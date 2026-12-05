// DayCycleUI.cs
// Location: Assets/Scripts/UI/DayCycleUI.cs
//
// The day's TEXT. Two pieces, both in DayCycle.uxml:
//   1. Day label (top-right, always on): "Day 1 · Morning"
//   2. Day card (upper-centre, fades in/out):
//        near the end of Dusk -> "A new day is dawning" / "Day 2 begins soon"
//        when the day loops   -> "Day 2" / "Good morning"  (then fades out)
//
// It only LISTENS to TimeOfDayManager's events - it never changes the time.
// Fades are a USS opacity transition; this script just adds/removes a class
// (same approach as AwardPopupUI and SpeedWarningUI).
//
// UPDATED (28 Nov 2026, stage 2): refreshes the label when a saved time is
// loaded (OnTimeSet). Marked "NEW (time save)".
//
// Setup: a new GameObject "DayCycleUI" with a UIDocument using the SAME
// Panel Settings as the HUD, Source Asset = DayCycle.uxml, then add this.
// Its own UIDocument means HUD.uxml doesn't need editing.

using System.Collections;
using UnityEngine;
using UnityEngine.UIElements;
using RelaxingDrive.World;

namespace RelaxingDrive.UI
{
    [RequireComponent(typeof(UIDocument))]
    public class DayCycleUI : MonoBehaviour
    {
        private const string CardHiddenClass = "day-card--hidden";
        private const float FadeSeconds = 0.6f; // keep in sync with DayCycle.uss transition-duration

        [Header("References")]
        [Tooltip("Found automatically if left empty.")]
        [SerializeField] private UIDocument uiDocument;

        [Tooltip("Found automatically if left empty.")]
        [SerializeField] private TimeOfDayManager timeOfDay;

        [Header("Settings")]
        [Tooltip("How long the 'Day 2 / Good morning' card stays fully visible.")]
        [SerializeField] private float newDayCardSeconds = 4f;

        [SerializeField] private bool showDebugLogs = true;

        private Label dayLabel;
        private VisualElement dayCard;
        private Label cardTitle;
        private Label cardMessage;

        private Coroutine hideRoutine;

        #region Unity Lifecycle

        private void Awake()
        {
            if (uiDocument == null)
            {
                uiDocument = GetComponent<UIDocument>(); // RequireComponent guarantees one
                Debug.LogWarning("[DayCycleUI] UI Document slot was empty - using the one on this GameObject.", this);
            }
        }

        // Start, not OnEnable: TimeOfDayManager.Instance is set in its Awake.
        private void Start()
        {
            ResolveTimeOfDay();

            if (timeOfDay != null)
            {
                timeOfDay.OnPeriodChanged += HandlePeriodChanged;
                timeOfDay.OnNewDayWarning += HandleNewDayWarning;
                timeOfDay.OnNewDay += HandleNewDay;
                timeOfDay.OnTimeSet += HandleTimeSet;   // NEW (time save)
            }

            StartCoroutine(InitializeWhenReady());
        }

        private void OnDestroy()
        {
            if (timeOfDay != null)
            {
                timeOfDay.OnPeriodChanged -= HandlePeriodChanged;
                timeOfDay.OnNewDayWarning -= HandleNewDayWarning;
                timeOfDay.OnNewDay -= HandleNewDay;
                timeOfDay.OnTimeSet -= HandleTimeSet;   // NEW (time save)
            }
        }

        #endregion

        #region Initialization

        /// <summary>Same wait-for-the-visual-tree pattern as the other HUD scripts.</summary>
        private IEnumerator InitializeWhenReady()
        {
            int framesWaited = 0;
            while ((uiDocument == null || uiDocument.rootVisualElement == null) && framesWaited < 60)
            {
                framesWaited++;
                yield return null;
            }

            if (uiDocument == null || uiDocument.rootVisualElement == null)
            {
                Debug.LogError("[DayCycleUI] rootVisualElement never became available - check Panel Settings and Source Asset.");
                yield break;
            }

            VisualElement root = uiDocument.rootVisualElement;
            dayLabel = root.Q<Label>("DayLabel");
            dayCard = root.Q<VisualElement>("DayCard");
            cardTitle = root.Q<Label>("DayCardTitle");
            cardMessage = root.Q<Label>("DayCardMessage");

            if (dayLabel == null || dayCard == null)
                Debug.LogWarning("[DayCycleUI] DayLabel or DayCard missing from DayCycle.uxml - check the UIDocument's Source Asset.");

            // The root fills the screen for layout; never let it block clicks.
            root.pickingMode = PickingMode.Ignore;

            dayCard?.AddToClassList(CardHiddenClass);
            RefreshDayLabel();

            if (showDebugLogs) Debug.Log($"[DayCycleUI] Ready after {framesWaited} frame(s)");
        }

        #endregion

        #region Event Handlers

        private void HandlePeriodChanged(DayPeriod period, int index) => RefreshDayLabel();

        // NEW (time save): a loaded save can change the day/period with no
        // period-change event, so refresh the label here too.
        private void HandleTimeSet(Core.TimeOfDayState state) => RefreshDayLabel();

        private void HandleNewDayWarning(int upcomingDay)
        {
            // Stays up until the new day actually arrives.
            ShowCard("A new day is dawning", $"Day {upcomingDay} begins soon", autoHide: false);
        }

        private void HandleNewDay(int dayNumber)
        {
            RefreshDayLabel();
            ShowCard($"Day {dayNumber}", "Good morning", autoHide: true);
        }

        #endregion

        #region Helpers

        private void RefreshDayLabel()
        {
            if (dayLabel == null || timeOfDay == null || timeOfDay.Data == null) return;
            dayLabel.text = $"Day {timeOfDay.DayNumber} · {timeOfDay.CurrentPeriod.DisplayName}";
        }

        private void ShowCard(string title, string message, bool autoHide)
        {
            if (dayCard == null) return;

            if (cardTitle != null) cardTitle.text = title;
            if (cardMessage != null) cardMessage.text = message;

            if (hideRoutine != null) StopCoroutine(hideRoutine);
            dayCard.RemoveFromClassList(CardHiddenClass);

            hideRoutine = autoHide ? StartCoroutine(HideAfter(newDayCardSeconds)) : null;
        }

        private IEnumerator HideAfter(float seconds)
        {
            // Realtime, so the card still clears if time is ever paused (photo mode).
            yield return new WaitForSecondsRealtime(seconds);
            dayCard.AddToClassList(CardHiddenClass);
            yield return new WaitForSecondsRealtime(FadeSeconds);
            hideRoutine = null;
        }

        private void ResolveTimeOfDay()
        {
            if (timeOfDay != null) return;

            timeOfDay = GetComponent<TimeOfDayManager>();
            if (timeOfDay == null) timeOfDay = TimeOfDayManager.Instance;
            if (timeOfDay == null) timeOfDay = FindFirstObjectByType<TimeOfDayManager>();

            if (timeOfDay != null)
                Debug.LogWarning($"[DayCycleUI] Time Of Day slot was empty - auto-found it on '{timeOfDay.name}'. " +
                                 "Drag it into the slot to silence this warning.", this);
            else
                Debug.LogWarning("[DayCycleUI] No TimeOfDayManager in the scene - day text won't update.", this);
        }

        #endregion
    }
}